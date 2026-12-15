using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IUnifiedDeviceMonitorService? _unifiedMonitor;
    private readonly IAdbService _adbService;
    private readonly IFastbootService _fastbootService;
    private readonly IAppLogger _logger;
    private readonly IDispatcherService _dispatcher;
    private readonly Action<NavigationSection> _navigate;
    private readonly Func<UnifiedDeviceInfo?, CancellationToken, Task>? _exportReportHandler;
    private readonly IDeviceIntelligenceService _intelligenceService;
    private bool _disposed;

    [ObservableProperty]
    private int _connectedDeviceCount;

    [ObservableProperty]
    private string _usbConnectionStatus = "Scanning USB bus...";

    [ObservableProperty]
    private bool _hasDevices;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private string _lastScanTimeDisplay = "Not yet scanned";

    [ObservableProperty]
    private ProtocolStatusInfo _adbStatus = new("ADB", "Standby (Phase 2)", "Initializing...", false);

    [ObservableProperty]
    private ProtocolStatusInfo _fastbootStatus = new("Fastboot", "Standby (Phase 2)", "Initializing...", false);

    [ObservableProperty]
    private DeviceIntelligenceResult _deviceIntelligence = new();

    public DashboardViewModel(
        IDeviceManagerService deviceManager,
        IAdbService adbService,
        IFastbootService fastbootService,
        IAppLogger logger,
        IDispatcherService dispatcher,
        Action<NavigationSection> navigate,
        IUnifiedDeviceMonitorService? unifiedMonitor = null,
        Func<UnifiedDeviceInfo?, CancellationToken, Task>? exportReportHandler = null,
        IDeviceIntelligenceService? intelligenceService = null)
    {
        _deviceManager = deviceManager;
        _unifiedMonitor = unifiedMonitor;
        _adbService = adbService;
        _fastbootService = fastbootService;
        _logger = logger;
        _dispatcher = dispatcher;
        _navigate = navigate;
        _exportReportHandler = exportReportHandler;
        _intelligenceService = intelligenceService ?? new DeviceIntelligenceService(logger: logger);
        _dispatcher = dispatcher;
        _navigate = navigate;

        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged += OnDevicesChanged;
            _unifiedMonitor.ErrorOccurred += OnErrorOccurred;
        }
        else
        {
            _deviceManager.DevicesChanged += OnDevicesChanged;
            _deviceManager.ErrorOccurred += OnErrorOccurred;
        }

        _logger.EntryLogged += OnEntryLogged;

        SyncDevices();
        SyncRecentActivity();
    }

    public ObservableCollection<UnifiedDeviceInfo> ConnectedDevices { get; } = [];
    public ObservableCollection<LogEntry> RecentActivity { get; } = [];

    public async Task LoadProtocolStatusesAsync(CancellationToken cancellationToken = default)
    {
        AdbStatus = await _adbService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        FastbootStatus = await _fastbootService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private async Task RefreshDevicesAsync(CancellationToken cancellationToken)
    {
        IsScanning = true;
        UsbConnectionStatus = "Scanning devices...";
        try
        {
            await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
            if (_unifiedMonitor is not null)
            {
                await _unifiedMonitor.RefreshAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _dispatcher.Invoke(SyncDevices);
        }
    }

    [RelayCommand]
    private void OpenDeviceManager() => _navigate(NavigationSection.DeviceManager);

    [RelayCommand]
    private void OpenLogs() => _navigate(NavigationSection.Logs);

    [RelayCommand]
    private Task ExportDiagnosticReportAsync(CancellationToken cancellationToken) =>
        _exportReportHandler is not null
            ? _exportReportHandler(ConnectedDevices.FirstOrDefault(), cancellationToken)
            : Task.CompletedTask;

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(SyncDevices);

    private void OnErrorOccurred(object? sender, string message) =>
        _dispatcher.Invoke(() =>
        {
            HasError = true;
            ErrorMessage = message;
            UsbConnectionStatus = "Detection Error";
            IsScanning = false;
        });

    private void OnEntryLogged(object? sender, LogEntry entry) =>
        _dispatcher.Invoke(SyncRecentActivity);

    private void SyncDevices()
    {
        ConnectedDevices.Clear();
        if (_unifiedMonitor is not null)
        {
            foreach (var device in _unifiedMonitor.Devices)
            {
                ConnectedDevices.Add(device);
            }

            IsScanning = _unifiedMonitor.IsRefreshing || _deviceManager.IsScanning;
            ErrorMessage = _unifiedMonitor.LastError ?? _deviceManager.LastError;
            var lastTime = _unifiedMonitor.LastUpdatedAt ?? _deviceManager.LastRefreshedAt;
            LastScanTimeDisplay = lastTime.HasValue
                ? lastTime.Value.ToLocalTime().ToString("HH:mm:ss")
                : "Not yet scanned";
        }
        else
        {
            foreach (var usb in _deviceManager.ConnectedDevices)
            {
                ConnectedDevices.Add(new UnifiedDeviceInfo
                {
                    StableId = $"usb:{usb.DeviceId}",
                    UsbInfo = usb,
                    Manufacturer = usb.Manufacturer,
                    Model = usb.Name,
                    ConnectionMode = UnifiedConnectionMode.UsbMtp,
                    ConnectionStatus = usb.Status,
                    FirstDetectedAt = usb.DetectedAt,
                    LastUpdatedAt = usb.DetectedAt
                });
            }

            IsScanning = _deviceManager.IsScanning;
            ErrorMessage = _deviceManager.LastError;
            LastScanTimeDisplay = _deviceManager.LastRefreshedAt.HasValue
                ? _deviceManager.LastRefreshedAt.Value.ToLocalTime().ToString("HH:mm:ss")
                : "Not yet scanned";
        }

        ConnectedDeviceCount = ConnectedDevices.Count;
        HasDevices = ConnectedDevices.Count > 0;
        HasError = !string.IsNullOrWhiteSpace(ErrorMessage);

        if (HasError)
        {
            UsbConnectionStatus = "Detection Error";
        }
        else if (HasDevices)
        {
            UsbConnectionStatus = ConnectedDevices.Count == 1
                ? $"1 Device ({ConnectedDevices[0].ConnectionModeDisplay})"
                : $"{ConnectedDevices.Count} Mobile Devices Connected";
        }
        else
        {
            UsbConnectionStatus = "No Mobile Device Connected";
        }

        DeviceIntelligence = _intelligenceService.Analyze(ConnectedDevices.FirstOrDefault());
    }

    private void SyncRecentActivity()
    {
        var recent = _logger.GetRecentEntries(12);
        RecentActivity.Clear();
        foreach (var entry in recent)
        {
            RecentActivity.Add(entry);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged -= OnDevicesChanged;
            _unifiedMonitor.ErrorOccurred -= OnErrorOccurred;
        }
        else
        {
            _deviceManager.DevicesChanged -= OnDevicesChanged;
            _deviceManager.ErrorOccurred -= OnErrorOccurred;
        }

        _logger.EntryLogged -= OnEntryLogged;
    }
}
