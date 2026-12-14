using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DashboardViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IAdbService _adbService;
    private readonly IFastbootService _fastbootService;
    private readonly IAppLogger _logger;
    private readonly IDispatcherService _dispatcher;
    private readonly Action<NavigationSection> _navigate;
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

    public DashboardViewModel(
        IDeviceManagerService deviceManager,
        IAdbService adbService,
        IFastbootService fastbootService,
        IAppLogger logger,
        IDispatcherService dispatcher,
        Action<NavigationSection> navigate)
    {
        _deviceManager = deviceManager;
        _adbService = adbService;
        _fastbootService = fastbootService;
        _logger = logger;
        _dispatcher = dispatcher;
        _navigate = navigate;

        _deviceManager.DevicesChanged += OnDevicesChanged;
        _deviceManager.ErrorOccurred += OnErrorOccurred;
        _logger.EntryLogged += OnEntryLogged;

        SyncDevices();
        SyncRecentActivity();
    }

    public ObservableCollection<UsbDeviceInfo> ConnectedDevices { get; } = [];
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
        UsbConnectionStatus = "Scanning USB devices...";
        try
        {
            await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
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
        var devices = _deviceManager.ConnectedDevices;
        ConnectedDevices.Clear();
        foreach (var device in devices)
        {
            ConnectedDevices.Add(device);
        }

        ConnectedDeviceCount = devices.Count;
        HasDevices = devices.Count > 0;
        IsScanning = _deviceManager.IsScanning;
        HasError = !string.IsNullOrWhiteSpace(_deviceManager.LastError);
        ErrorMessage = _deviceManager.LastError;

        LastScanTimeDisplay = _deviceManager.LastRefreshedAt.HasValue
            ? _deviceManager.LastRefreshedAt.Value.ToLocalTime().ToString("HH:mm:ss")
            : "Not yet scanned";

        if (HasError)
        {
            UsbConnectionStatus = "Detection Error";
        }
        else if (HasDevices)
        {
            UsbConnectionStatus = devices.Count == 1
                ? "1 Mobile Device Connected"
                : $"{devices.Count} Mobile Devices Connected";
        }
        else
        {
            UsbConnectionStatus = "No Mobile Device Connected";
        }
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
        _deviceManager.DevicesChanged -= OnDevicesChanged;
        _deviceManager.ErrorOccurred -= OnErrorOccurred;
        _logger.EntryLogged -= OnEntryLogged;
    }
}
