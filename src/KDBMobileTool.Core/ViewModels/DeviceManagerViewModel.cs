using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DeviceManagerViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IDispatcherService _dispatcher;
    private bool _disposed;

    [ObservableProperty]
    private UsbDeviceInfo? _selectedDevice;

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
    private string _modeLabel = "Mobile Servicing Devices";

    [ObservableProperty]
    private string _lastRefreshedDisplay = "Not yet scanned";

    public DeviceManagerViewModel(
        IDeviceManagerService deviceManager,
        IDispatcherService dispatcher)
    {
        _deviceManager = deviceManager;
        _dispatcher = dispatcher;

        _deviceManager.DevicesChanged += OnDevicesChanged;
        _deviceManager.ErrorOccurred += OnErrorOccurred;

        SyncFromService();
    }

    public ObservableCollection<UsbDeviceInfo> Devices { get; } = [];

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        IsScanning = true;
        UpdateEmptyState();
        try
        {
            await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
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

    partial void OnShowAllUsbHardwareChanged(bool value)
    {
        ModeLabel = value ? "All USB Hardware (Advanced Diagnostics)" : "Mobile Servicing Devices";
        SyncFromService();
    }

    private void SyncFromService()
    {
        var previousSelectedId = SelectedDevice?.DeviceId;
        var currentDevices = ShowAllUsbHardware
            ? _deviceManager.AllUsbDevices
            : _deviceManager.ConnectedDevices;

        Devices.Clear();
        foreach (var device in currentDevices)
        {
            Devices.Add(device);
        }

        if (!string.IsNullOrWhiteSpace(previousSelectedId))
        {
            SelectedDevice = Devices.FirstOrDefault(d =>
                d.DeviceId.Equals(previousSelectedId, StringComparison.OrdinalIgnoreCase));
        }

        HasDevices = Devices.Count > 0;
        IsScanning = _deviceManager.IsScanning;
        HasError = !string.IsNullOrWhiteSpace(_deviceManager.LastError);
        ErrorMessage = _deviceManager.LastError;
        LastRefreshedDisplay = _deviceManager.LastRefreshedAt.HasValue
            ? _deviceManager.LastRefreshedAt.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
            : "Not yet scanned";

        UpdateEmptyState();
    }

    private void UpdateEmptyState() =>
        IsEmpty = !HasDevices && !HasError && !IsScanning;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _deviceManager.DevicesChanged -= OnDevicesChanged;
        _deviceManager.ErrorOccurred -= OnErrorOccurred;
    }
}
