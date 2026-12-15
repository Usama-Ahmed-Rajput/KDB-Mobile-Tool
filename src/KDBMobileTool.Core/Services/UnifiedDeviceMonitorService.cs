using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Correlates Windows USB PnP events with ADB and Fastboot into a unified, deduplicated device list.
/// Uses debounced USB event triggers and single-flight SemaphoreSlim synchronization without aggressive polling.
/// </summary>
public sealed class UnifiedDeviceMonitorService : IUnifiedDeviceMonitorService
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IAdbService _adbService;
    private readonly IFastbootService _fastbootService;
    private readonly IDriverInspectionService? _driverInspectionService;
    private readonly ISerialPortDetector? _serialPortDetector;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _debounceDelay;
    private readonly TimeSpan _authWatchInterval;

    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly object _stateLock = new();
    private readonly Dictionary<string, UnifiedDeviceInfo> _devices = new(StringComparer.OrdinalIgnoreCase);

    private CancellationTokenSource? _lifecycleCts;
    private CancellationTokenSource? _debounceCts;
    private CancellationTokenSource? _authWatchCts;
    private bool _isStarted;
    private bool _isRefreshing;
    private bool _disposed;

    public UnifiedDeviceMonitorService(
        IDeviceManagerService deviceManager,
        IAdbService adbService,
        IFastbootService fastbootService,
        IAppLogger logger,
        TimeSpan? debounceDelay = null,
        TimeSpan? authWatchInterval = null,
        IDriverInspectionService? driverInspectionService = null,
        ISerialPortDetector? serialPortDetector = null)
    {
        _deviceManager = deviceManager ?? throw new ArgumentNullException(nameof(deviceManager));
        _adbService = adbService ?? throw new ArgumentNullException(nameof(adbService));
        _fastbootService = fastbootService ?? throw new ArgumentNullException(nameof(fastbootService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _debounceDelay = debounceDelay ?? TimeSpan.FromMilliseconds(350);
        _authWatchInterval = authWatchInterval ?? TimeSpan.FromMilliseconds(3000);
        _driverInspectionService = driverInspectionService;
        _serialPortDetector = serialPortDetector;
    }

    public IReadOnlyList<UnifiedDeviceInfo> Devices
    {
        get
        {
            lock (_stateLock)
            {
                return _devices.Values
                    .OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.StableId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    public bool IsRefreshing
    {
        get
        {
            lock (_stateLock)
            {
                return _isRefreshing;
            }
        }
    }

    public string? LastError { get; private set; }
    public DateTimeOffset? LastUpdatedAt { get; private set; }

    public event EventHandler? DevicesChanged;
    public event EventHandler<string>? ErrorOccurred;

    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isStarted)
        {
            return;
        }

        _lifecycleCts = new CancellationTokenSource();
        _deviceManager.DevicesChanged += OnUsbDevicesChanged;
        _isStarted = true;
        _logger.LogInfo("Monitor", "Unified device monitor started.");
    }

    public void Stop()
    {
        if (!_isStarted)
        {
            return;
        }

        _isStarted = false;
        _deviceManager.DevicesChanged -= OnUsbDevicesChanged;

        CancelAndDispose(ref _debounceCts);
        CancelAndDispose(ref _authWatchCts);
        CancelAndDispose(ref _lifecycleCts);
        _logger.LogInfo("Monitor", "Unified device monitor stopped.");
    }

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        using var linkedCts = _lifecycleCts is not null
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifecycleCts.Token)
            : CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var ct = linkedCts.Token;

        await _refreshLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            lock (_stateLock)
            {
                _isRefreshing = true;
            }

            LastError = null;
            var usbDevices = _deviceManager.ConnectedDevices;

            var adbDevices = Array.Empty<AdbDeviceInfo>() as IReadOnlyList<AdbDeviceInfo>;
            if (_adbService.LocateExecutable().IsFound)
            {
                var adbResult = await _adbService.EnumerateDevicesAsync(fetchProperties: true, ct)
                    .ConfigureAwait(false);
                if (adbResult.Success)
                {
                    adbDevices = adbResult.Devices;
                }
            }

            var fastbootDevices = Array.Empty<FastbootDeviceInfo>() as IReadOnlyList<FastbootDeviceInfo>;
            if (_fastbootService.LocateExecutable().IsFound)
            {
                var fbResult = await _fastbootService.EnumerateDevicesAsync(fetchDetails: true, ct)
                    .ConfigureAwait(false);
                if (fbResult.Success)
                {
                    fastbootDevices = fbResult.Devices;
                }
            }

            ct.ThrowIfCancellationRequested();

            IReadOnlyDictionary<string, DriverInfo> driverMap = new Dictionary<string, DriverInfo>(StringComparer.OrdinalIgnoreCase);
            if (_driverInspectionService is not null && _deviceManager.ConnectedDevices.Count > 0)
            {
                var driverResult = await _driverInspectionService.InspectDriversAsync(includeAllUsb: false, ct)
                    .ConfigureAwait(false);
                if (driverResult.Success)
                {
                    driverMap = driverResult.Drivers
                        .GroupBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                }
            }

            IReadOnlyList<SerialPortInfo> serialPorts = Array.Empty<SerialPortInfo>();
            if (_serialPortDetector is not null && _deviceManager.ConnectedDevices.Count > 0)
            {
                serialPorts = await _serialPortDetector.EnumeratePortsAsync(ct).ConfigureAwait(false);
            }

            // Re-read USB snapshot after protocol queries to guard against mid-refresh USB disconnection.
            var latestUsbDevices = _deviceManager.ConnectedDevices;
            var unified = CorrelateDevices(latestUsbDevices, adbDevices, fastbootDevices, driverMap, serialPorts);

            bool hasPendingAuth;
            lock (_stateLock)
            {
                var now = DateTimeOffset.Now;
                var nextMap = new Dictionary<string, UnifiedDeviceInfo>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in unified)
                {
                    var firstDetected = _devices.TryGetValue(item.StableId, out var existing)
                        ? existing.FirstDetectedAt
                        : now;

                    nextMap[item.StableId] = item with
                    {
                        FirstDetectedAt = firstDetected,
                        LastUpdatedAt = now
                    };
                }

                _devices.Clear();
                foreach (var kvp in nextMap)
                {
                    _devices[kvp.Key] = kvp.Value;
                }

                LastUpdatedAt = now;
                _isRefreshing = false;
                hasPendingAuth = _devices.Values.Any(d =>
                    d.ConnectionMode is UnifiedConnectionMode.AdbUnauthorized or UnifiedConnectionMode.AdbOffline);
            }

            UpdateAuthorizationWatcher(hasPendingAuth);
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            lock (_stateLock)
            {
                _isRefreshing = false;
            }

            LastError = $"Unified device refresh failed: {ex.Message}";
            _logger.LogError("Monitor", LastError, ex);
            ErrorOccurred?.Invoke(this, LastError);
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            lock (_stateLock)
            {
                _isRefreshing = false;
            }

            if (!_disposed)
            {
                try
                {
                    _refreshLock.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Ignore release race during disposal.
                }
            }
        }
    }

    private void OnUsbDevicesChanged(object? sender, EventArgs e)
    {
        if (!_isStarted || _disposed)
        {
            return;
        }

        ScheduleDebouncedRefresh();
    }

    private void ScheduleDebouncedRefresh()
    {
        CancellationTokenSource? newCts = null;
        lock (_stateLock)
        {
            if (!_isStarted || _disposed || _lifecycleCts is null)
            {
                return;
            }

            CancelAndDispose(ref _debounceCts);
            _debounceCts = CancellationTokenSource.CreateLinkedTokenSource(_lifecycleCts.Token);
            newCts = _debounceCts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(_debounceDelay, newCts.Token).ConfigureAwait(false);
                await RefreshAsync(newCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when superseded by a newer USB event or shutdown.
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Monitor", $"Debounced refresh error: {ex.Message}");
            }
        });
    }

    private void UpdateAuthorizationWatcher(bool hasPendingAuth)
    {
        if (!_isStarted || _disposed || _lifecycleCts is null)
        {
            return;
        }

        if (!hasPendingAuth)
        {
            CancelAndDispose(ref _authWatchCts);
            return;
        }

        lock (_stateLock)
        {
            if (_authWatchCts is not null)
            {
                return;
            }

            _authWatchCts = CancellationTokenSource.CreateLinkedTokenSource(_lifecycleCts.Token);
            var watchToken = _authWatchCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    while (!watchToken.IsCancellationRequested)
                    {
                        await Task.Delay(_authWatchInterval, watchToken).ConfigureAwait(false);
                        await RefreshAsync(watchToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected when authorization completes or monitor stops.
                }
            });
        }
    }

    private static IReadOnlyList<UnifiedDeviceInfo> CorrelateDevices(
        IReadOnlyList<UsbDeviceInfo> usbDevices,
        IReadOnlyList<AdbDeviceInfo> adbDevices,
        IReadOnlyList<FastbootDeviceInfo> fastbootDevices,
        IReadOnlyDictionary<string, DriverInfo> driverMap,
        IReadOnlyList<SerialPortInfo> serialPorts)
    {
        var results = new Dictionary<string, UnifiedDeviceInfo>(StringComparer.OrdinalIgnoreCase);
        var matchedAdb = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matchedFastboot = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var usb in usbDevices)
        {
            var usbSerial = ExtractUsbSerial(usb.DeviceId);
            AdbDeviceInfo? adb = null;
            FastbootDeviceInfo? fb = null;

            if (!string.IsNullOrWhiteSpace(usbSerial))
            {
                adb = adbDevices.FirstOrDefault(a => a.Serial.Equals(usbSerial, StringComparison.OrdinalIgnoreCase));
                fb = fastbootDevices.FirstOrDefault(f => f.Serial.Equals(usbSerial, StringComparison.OrdinalIgnoreCase));
            }

            // Fallback correlation when only 1 USB mobile device and 1 protocol device exist without matching PnP serial.
            if (adb is null && usbDevices.Count == 1 && adbDevices.Count == 1 && matchedAdb.Count == 0 &&
                (usb.MobileCategory == MobileDeviceCategory.AdbInterface || usb.MobileCategory == MobileDeviceCategory.AndroidComposite))
            {
                adb = adbDevices[0];
            }

            if (fb is null && usbDevices.Count == 1 && fastbootDevices.Count == 1 && matchedFastboot.Count == 0 &&
                usb.MobileCategory == MobileDeviceCategory.FastbootInterface)
            {
                fb = fastbootDevices[0];
            }

            if (adb is not null)
            {
                matchedAdb.Add(adb.Serial);
            }

            if (fb is not null)
            {
                matchedFastboot.Add(fb.Serial);
            }

            var serial = adb?.Serial ?? fb?.Serial ?? usbSerial ?? "Unknown";
            var stableId = serial != "Unknown" ? $"serial:{serial}" : $"usb:{usb.DeviceId}";
            var port = SerialPortAnalyzer.CorrelatePort(usb, serialPorts);

            var entry = BuildUnifiedEntry(stableId, usb, adb, fb, driverMap.GetValueOrDefault(usb.DeviceId), port);
            if (!results.ContainsKey(stableId))
            {
                results[stableId] = entry;
            }
        }

        foreach (var adb in adbDevices.Where(a => !matchedAdb.Contains(a.Serial)))
        {
            var stableId = $"serial:{adb.Serial}";
            if (!results.ContainsKey(stableId))
            {
                results[stableId] = BuildUnifiedEntry(stableId, null, adb, null, null, null);
            }
        }

        foreach (var fb in fastbootDevices.Where(f => !matchedFastboot.Contains(f.Serial)))
        {
            var stableId = $"serial:{fb.Serial}";
            if (!results.ContainsKey(stableId))
            {
                results[stableId] = BuildUnifiedEntry(stableId, null, null, fb, null, null);
            }
        }

        return results.Values.ToList();
    }

    private static UnifiedDeviceInfo BuildUnifiedEntry(
        string stableId,
        UsbDeviceInfo? usb,
        AdbDeviceInfo? adb,
        FastbootDeviceInfo? fb,
        DriverInfo? driverInfo,
        SerialPortInfo? serialPort)
    {
        var mode = DetermineMode(usb, adb, fb, serialPort);
        var manufacturer = FirstKnown(adb?.Manufacturer, usb?.Manufacturer);
        var model = FirstKnown(adb?.Model, fb?.Product, usb?.Name);
        var serial = FirstKnown(adb?.Serial, fb?.Serial, ExtractUsbSerial(usb?.DeviceId));
        var chipset = SerialPortAnalyzer.BuildChipsetInfo(usb, adb, fb, serialPort, mode);

        return new UnifiedDeviceInfo
        {
            StableId = stableId,
            UsbInfo = usb,
            AdbInfo = adb,
            FastbootInfo = fb,
            DriverInfo = driverInfo,
            SerialPortInfo = serialPort,
            ChipsetInfo = chipset,
            Manufacturer = manufacturer,
            Model = model,
            SerialNumber = serial,
            ConnectionMode = mode,
            ConnectionStatus = usb?.Status ?? DeviceStatus.Connected
        };
    }

    private static UnifiedConnectionMode DetermineMode(
        UsbDeviceInfo? usb,
        AdbDeviceInfo? adb,
        FastbootDeviceInfo? fb,
        SerialPortInfo? serialPort)
    {
        if (fb is not null)
        {
            return UnifiedConnectionMode.Fastboot;
        }

        if (adb is not null)
        {
            return adb.State switch
            {
                AdbDeviceState.Device => UnifiedConnectionMode.Adb,
                AdbDeviceState.Unauthorized => UnifiedConnectionMode.AdbUnauthorized,
                AdbDeviceState.Offline => UnifiedConnectionMode.AdbOffline,
                AdbDeviceState.Recovery => UnifiedConnectionMode.Recovery,
                AdbDeviceState.Sideload => UnifiedConnectionMode.Sideload,
                _ => UnifiedConnectionMode.Unknown
            };
        }

        if (usb is not null)
        {
            if (usb.MobileCategory == MobileDeviceCategory.QualcommEdl ||
                serialPort?.Category == SerialPortCategory.QualcommEdl)
            {
                return UnifiedConnectionMode.QualcommEdl;
            }

            if (usb.MobileCategory == MobileDeviceCategory.MediaTekPreloader ||
                serialPort?.Category == SerialPortCategory.MediaTekPreloader)
            {
                return UnifiedConnectionMode.MediaTekBrom;
            }

            if (IsSamsungDownloadMode(usb, serialPort))
            {
                return UnifiedConnectionMode.SamsungDownloadMode;
            }

            return usb.MobileCategory switch
            {
                MobileDeviceCategory.FastbootInterface => UnifiedConnectionMode.Fastboot,
                MobileDeviceCategory.AdbInterface => UnifiedConnectionMode.Adb,
                MobileDeviceCategory.None => UnifiedConnectionMode.Unknown,
                _ => UnifiedConnectionMode.UsbMtp
            };
        }

        return UnifiedConnectionMode.Unknown;
    }

    private static bool IsSamsungDownloadMode(UsbDeviceInfo usb, SerialPortInfo? serialPort)
    {
        var isSamsung = string.Equals(usb.VendorId, "04E8", StringComparison.OrdinalIgnoreCase) ||
                        usb.MobileCategory == MobileDeviceCategory.SamsungMobile;
        if (!isSamsung)
        {
            return false;
        }

        if (string.Equals(usb.ProductId, "685D", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var text = $"{usb.Name} {usb.Description} {serialPort?.Description}".Trim();
        return text.Contains("Download Mode", StringComparison.OrdinalIgnoreCase) ||
               text.Contains("Gadget Serial", StringComparison.OrdinalIgnoreCase);
    }

    private static string? ExtractUsbSerial(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        var parts = deviceId.Split('\\');
        if (parts.Length >= 3)
        {
            var candidate = parts[2].Trim();
            // Windows auto-generated instance IDs contain '&' (e.g. 6&1234AB&0&1), not real hardware serials.
            if (!string.IsNullOrWhiteSpace(candidate) && !candidate.Contains('&'))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string FirstKnown(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) &&
                !candidate.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return candidate.Trim();
            }
        }

        return "Unknown";
    }

    private static void CancelAndDispose(ref CancellationTokenSource? cts)
    {
        var current = cts;
        cts = null;
        if (current is null)
        {
            return;
        }

        try
        {
            current.Cancel();
        }
        catch
        {
            // Ignore cancellation race.
        }
        finally
        {
            current.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _refreshLock.Dispose();
    }
}
