using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DeviceManagerViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IUnifiedDeviceMonitorService? _unifiedMonitor;
    private readonly IDispatcherService _dispatcher;
    private readonly Func<UnifiedDeviceInfo?, CancellationToken, Task>? _exportReportHandler;
    private readonly IDeviceIntelligenceService _intelligenceService;
    private bool _disposed;

    [ObservableProperty]
    private UsbDeviceInfo? _selectedDevice;

    [ObservableProperty]
    private UnifiedDeviceInfo? _selectedUnifiedDevice;

    [ObservableProperty]
    private DeviceIntelligenceResult _selectedDeviceIntelligence = new();

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _hasDevices;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _showAllUsbHardware;

    [ObservableProperty]
    private string _modeLabel = "Unified Mobile Servicing Devices";

    [ObservableProperty]
    private string _lastRefreshedDisplay = "Not yet scanned";

    public DeviceManagerViewModel(
        IDeviceManagerService deviceManager,
        IDispatcherService dispatcher,
        IUnifiedDeviceMonitorService? unifiedMonitor = null,
        Func<UnifiedDeviceInfo?, CancellationToken, Task>? exportReportHandler = null,
        IDeviceIntelligenceService? intelligenceService = null)
    {
        _deviceManager = deviceManager;
        _unifiedMonitor = unifiedMonitor;
        _dispatcher = dispatcher;
        _exportReportHandler = exportReportHandler;
        _intelligenceService = intelligenceService ?? new DeviceIntelligenceService();
        _deviceManager = deviceManager;
        _unifiedMonitor = unifiedMonitor;
        _dispatcher = dispatcher;

        _deviceManager.DevicesChanged += OnDevicesChanged;
        _deviceManager.ErrorOccurred += OnErrorOccurred;

        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged += OnDevicesChanged;
            _unifiedMonitor.ErrorOccurred += OnErrorOccurred;
        }

        SyncFromService();
    }

    public ObservableCollection<UsbDeviceInfo> Devices { get; } = [];
    public ObservableCollection<UnifiedDeviceInfo> UnifiedDevices { get; } = [];

    public bool ShowUnifiedTable => !ShowAllUsbHardware && HasDevices;
    public bool ShowRawUsbTable => ShowAllUsbHardware && HasDevices;

    partial void OnShowAllUsbHardwareChanged(bool value)
    {
        ModeLabel = value ? "All USB Hardware (Advanced Diagnostics)" : "Unified Mobile Servicing Devices";
        SyncFromService();
    }

    partial void OnSelectedUnifiedDeviceChanged(UnifiedDeviceInfo? value)
    {
        SelectedDeviceIntelligence = _intelligenceService.Analyze(value);
    }

    [RelayCommand]
    private Task ExportDiagnosticReportAsync(CancellationToken cancellationToken) =>
        _exportReportHandler is not null
            ? _exportReportHandler(SelectedUnifiedDevice ?? UnifiedDevices.FirstOrDefault(), cancellationToken)
            : Task.CompletedTask;

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        IsScanning = true;
        UpdateEmptyState();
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
            _dispatcher.Invoke(SyncFromService);
        }
    }

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(SyncFromService);

    private void OnErrorOccurred(object? sender, string message) =>
        _dispatcher.Invoke(() =>
        {
            HasError = true;
            ErrorMessage = message;
            IsScanning = false;
            UpdateEmptyState();
        });

    private void SyncFromService()
    {
        var previousSelectedId = SelectedDevice?.DeviceId;
        var previousUnifiedId = SelectedUnifiedDevice?.StableId;

        var rawDevices = ShowAllUsbHardware
            ? _deviceManager.AllUsbDevices
            : _deviceManager.ConnectedDevices;

        Devices.Clear();
        foreach (var device in rawDevices)
        {
            Devices.Add(device);
        }

        SelectedDevice = !string.IsNullOrWhiteSpace(previousSelectedId)
            ? Devices.FirstOrDefault(d => d.DeviceId.Equals(previousSelectedId, StringComparison.OrdinalIgnoreCase))
            : null;

        UnifiedDevices.Clear();
        if (_unifiedMonitor is not null)
        {
            foreach (var u in _unifiedMonitor.Devices)
            {
                UnifiedDevices.Add(u);
            }
        }
        else
        {
            foreach (var usb in _deviceManager.ConnectedDevices)
            {
                UnifiedDevices.Add(new UnifiedDeviceInfo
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
        }

        SelectedUnifiedDevice = !string.IsNullOrWhiteSpace(previousUnifiedId)
            ? UnifiedDevices.FirstOrDefault(d => d.StableId.Equals(previousUnifiedId, StringComparison.OrdinalIgnoreCase))
            : UnifiedDevices.FirstOrDefault();

        SelectedDeviceIntelligence = _intelligenceService.Analyze(SelectedUnifiedDevice);

        HasDevices = ShowAllUsbHardware ? Devices.Count > 0 : UnifiedDevices.Count > 0;
        IsScanning = _deviceManager.IsScanning || (_unifiedMonitor?.IsRefreshing ?? false);
        ErrorMessage = _unifiedMonitor?.LastError ?? _deviceManager.LastError;
        HasError = !string.IsNullOrWhiteSpace(ErrorMessage);

        var lastTime = _unifiedMonitor?.LastUpdatedAt ?? _deviceManager.LastRefreshedAt;
        LastRefreshedDisplay = lastTime.HasValue
            ? lastTime.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
            : "Not yet scanned";

        UpdateEmptyState();
        OnPropertyChanged(nameof(ShowUnifiedTable));
        OnPropertyChanged(nameof(ShowRawUsbTable));
    }

    private void UpdateEmptyState()
    {
        IsEmpty = !HasDevices && !HasError && !IsScanning;
        OnPropertyChanged(nameof(ShowUnifiedTable));
        OnPropertyChanged(nameof(ShowRawUsbTable));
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

        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged -= OnDevicesChanged;
            _unifiedMonitor.ErrorOccurred -= OnErrorOccurred;
        }
    }
}
