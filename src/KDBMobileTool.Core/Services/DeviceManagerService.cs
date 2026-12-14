using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Thread-safe manager for enumerated USB devices and real-time arrival/removal events.
/// </summary>
public sealed class DeviceManagerService : IDeviceManagerService
{
    private readonly IUsbDeviceDetector _detector;
    private readonly IMobileDeviceClassifier _classifier;
    private readonly ISettingsService _settingsService;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly object _stateLock = new();
    private readonly Dictionary<string, UsbDeviceInfo> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _removedDuringScan = new(StringComparer.OrdinalIgnoreCase);

    private bool _isMonitoring;
    private bool _isScanning;
    private bool _disposed;

    public DeviceManagerService(
        IUsbDeviceDetector detector,
        IMobileDeviceClassifier classifier,
        ISettingsService settingsService,
        IAppLogger logger)
    {
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        _detector.DeviceArrived += OnDetectorDeviceArrived;
        _detector.DeviceRemoved += OnDetectorDeviceRemoved;
        _detector.DetectionError += OnDetectorError;
    }

    public IReadOnlyList<UsbDeviceInfo> ConnectedDevices
    {
        get
        {
            lock (_stateLock)
            {
                return _devices.Values
                    .Where(d => d.IsMobileServicingDevice)
                    .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    public IReadOnlyList<UsbDeviceInfo> AllUsbDevices
    {
        get
        {
            lock (_stateLock)
            {
                return _devices.Values
                    .OrderByDescending(d => d.IsMobileServicingDevice)
                    .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
    }

    public bool IsScanning
    {
        get
        {
            lock (_stateLock)
            {
                return _isScanning;
            }
        }
    }

    public string? LastError { get; private set; }
    public DateTimeOffset? LastRefreshedAt { get; private set; }

    public event EventHandler? DevicesChanged;
    public event EventHandler<string>? ErrorOccurred;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        await _refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            lock (_stateLock)
            {
                _isScanning = true;
                _removedDuringScan.Clear();
            }

            LastError = null;
            var includeGeneric = _settingsService.Current.IncludeGenericUsbControllers;
            var enumerated = await _detector
                .EnumerateDevicesAsync(includeGeneric, cancellationToken)
                .ConfigureAwait(false);

            int mobileCount;
            int totalCount;
            lock (_stateLock)
            {
                _devices.Clear();
                foreach (var rawDevice in enumerated)
                {
                    // Guard against devices that disconnected while enumeration was in flight.
                    if (_removedDuringScan.Contains(rawDevice.DeviceId))
                    {
                        continue;
                    }

                    var classified = ApplyClassification(rawDevice);
                    _devices[classified.DeviceId] = classified;
                }

                mobileCount = _devices.Values.Count(d => d.IsMobileServicingDevice);
                totalCount = _devices.Count;
                LastRefreshedAt = DateTimeOffset.Now;
                _isScanning = false;
                _removedDuringScan.Clear();
            }

            _logger.LogInfo("USB", $"USB scan completed. {mobileCount} mobile device(s) detected ({totalCount} USB endpoint(s) inspected).");
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("USB", "USB device scan was cancelled.");
            throw;
        }
        catch (Exception ex)
        {
            lock (_stateLock)
            {
                _isScanning = false;
                _removedDuringScan.Clear();
            }

            LastError = $"USB detection failed: {ex.Message}";
            _logger.LogError("USB", "USB device enumeration failed.", ex);
            ErrorOccurred?.Invoke(this, LastError);
            DevicesChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            lock (_stateLock)
            {
                _isScanning = false;
                _removedDuringScan.Clear();
            }

            if (!_disposed)
            {
                try
                {
                    _refreshLock.Release();
                }
                catch (ObjectDisposedException)
                {
                    // Shutdown disposed the semaphore while a scan was finishing.
                }
            }
        }
    }

    public void StartMonitoring()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (_isMonitoring)
        {
            return;
        }

        try
        {
            _detector.StartMonitoring();
            _isMonitoring = true;
            _logger.LogInfo("USB", "Started real-time USB arrival/removal monitoring.");
        }
        catch (Exception ex)
        {
            LastError = $"Unable to start USB monitoring: {ex.Message}";
            _logger.LogError("USB", "Failed to start USB monitoring.", ex);
            ErrorOccurred?.Invoke(this, LastError);
        }
    }

    public void StopMonitoring()
    {
        if (!_isMonitoring)
        {
            return;
        }

        try
        {
            _detector.StopMonitoring();
            _isMonitoring = false;
            _logger.LogInfo("USB", "Stopped USB arrival/removal monitoring.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning("USB", $"Error while stopping USB monitoring: {ex.Message}");
        }
    }

    private void OnDetectorDeviceArrived(object? sender, UsbDeviceInfo device)
    {
        if (!_settingsService.Current.AutoRefreshOnUsbChange)
        {
            return;
        }

        var classified = ApplyClassification(device);

        bool isNew;
        lock (_stateLock)
        {
            _removedDuringScan.Remove(classified.DeviceId);
            isNew = !_devices.ContainsKey(classified.DeviceId);
            _devices[classified.DeviceId] = classified;
            LastRefreshedAt = DateTimeOffset.Now;
        }

        LastError = null;
        if (classified.IsMobileServicingDevice)
        {
            if (isNew)
            {
                _logger.LogInfo("Mobile", $"Mobile device connected: {classified.Name} [{classified.InterfaceClassification}] ({classified.DeviceId})");
            }
            else
            {
                _logger.LogDebug("Mobile", $"Mobile device updated: {classified.Name} [{classified.InterfaceClassification}] ({classified.DeviceId})");
            }
        }
        else if (isNew)
        {
            _logger.LogDebug("USB", $"Non-mobile USB hardware detected (excluded from mobile list): {classified.Name} ({classified.DeviceId})");
        }

        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnDetectorDeviceRemoved(object? sender, string deviceId)
    {
        if (!_settingsService.Current.AutoRefreshOnUsbChange)
        {
            return;
        }

        UsbDeviceInfo? removedDevice = null;
        bool existed;
        lock (_stateLock)
        {
            if (_isScanning)
            {
                _removedDuringScan.Add(deviceId);
            }

            existed = _devices.Remove(deviceId, out removedDevice);
            LastRefreshedAt = DateTimeOffset.Now;
        }

        if (existed && removedDevice is not null && removedDevice.IsMobileServicingDevice)
        {
            _logger.LogInfo("Mobile", $"Mobile device disconnected: {removedDevice.Name} [{removedDevice.InterfaceClassification}] ({deviceId})");
        }
        else
        {
            _logger.LogDebug("USB", existed && removedDevice is not null
                ? $"Non-mobile USB hardware disconnected: {removedDevice.Name} ({deviceId})"
                : $"USB endpoint disconnected: {deviceId}");
        }

        DevicesChanged?.Invoke(this, EventArgs.Empty);
    }

    private UsbDeviceInfo ApplyClassification(UsbDeviceInfo device)
    {
        var result = _classifier.Classify(device);
        return device with
        {
            MobileCategory = result.Category,
            InterfaceClassification = result.InterfaceLabel,
            ClassificationReason = result.MatchReason
        };
    }

    private void OnDetectorError(object? sender, string message)
    {
        LastError = message;
        _logger.LogError("USB", $"USB monitor reported an error: {message}");
        ErrorOccurred?.Invoke(this, message);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopMonitoring();
        _detector.DeviceArrived -= OnDetectorDeviceArrived;
        _detector.DeviceRemoved -= OnDetectorDeviceRemoved;
        _detector.DetectionError -= OnDetectorError;
        _detector.Dispose();
        _refreshLock.Dispose();
    }
}
