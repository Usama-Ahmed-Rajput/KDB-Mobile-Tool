using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class AdbWorkspaceViewModel : ObservableObject
{
    private readonly IAdbService _adbService;
    private readonly IDispatcherService _dispatcher;
    private readonly IConfirmationService? _confirmationService;

    [ObservableProperty]
    private string _serviceStatus = "Checking...";

    [ObservableProperty]
    private string _executablePathDisplay = "Not detected";

    [ObservableProperty]
    private string _executableSourceDisplay = string.Empty;

    [ObservableProperty]
    private string _versionDisplay = "Unknown";

    [ObservableProperty]
    private string _serverStatus = "Unknown";

    [ObservableProperty]
    private int _connectedDeviceCount;

    [ObservableProperty]
    private bool _isAdbAvailable;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _hasDevices;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _statusMessage = "Initializing ADB workspace...";

    [ObservableProperty]
    private AdbDeviceInfo? _selectedDevice;

    public AdbWorkspaceViewModel(
        IAdbService adbService,
        IDispatcherService dispatcher,
        IConfirmationService? confirmationService = null)
    {
        _adbService = adbService ?? throw new ArgumentNullException(nameof(adbService));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _confirmationService = confirmationService;
    }

    public ObservableCollection<AdbDeviceInfo> Devices { get; } = [];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var versionInfo = await _adbService.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() =>
        {
            IsAdbAvailable = versionInfo.IsInstalled;
            ExecutablePathDisplay = versionInfo.ExecutablePath ?? "Not installed";
            ExecutableSourceDisplay = versionInfo.SourceDescription;
            VersionDisplay = versionInfo.VersionText;

            if (!versionInfo.IsInstalled)
            {
                ServiceStatus = "ADB Not Found";
                ServerStatus = "Unavailable";
                HasError = true;
                StatusMessage = versionInfo.ErrorMessage
                    ?? "adb.exe not found. Configure the path in Settings or install Android Platform-Tools.";
            }
            else
            {
                ServiceStatus = "Ready";
                HasError = false;
                StatusMessage = "ADB executable detected.";
            }
        });

        if (versionInfo.IsInstalled)
        {
            await RefreshDevicesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private async Task RefreshDevicesAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        HasError = false;
        StatusMessage = "Scanning ADB devices...";

        try
        {
            var result = await _adbService.EnumerateDevicesAsync(fetchProperties: true, cancellationToken)
                .ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                var previousSerial = SelectedDevice?.Serial;
                Devices.Clear();
                foreach (var device in result.Devices)
                {
                    Devices.Add(device);
                }

                SelectedDevice = !string.IsNullOrWhiteSpace(previousSerial)
                    ? Devices.FirstOrDefault(d => d.Serial.Equals(previousSerial, StringComparison.OrdinalIgnoreCase))
                      ?? Devices.FirstOrDefault()
                    : Devices.FirstOrDefault();

                ConnectedDeviceCount = Devices.Count;
                HasDevices = Devices.Count > 0;
                ServerStatus = result.IsServerRunning ? "Running" : "Stopped";
                HasError = !result.Success;
                StatusMessage = result.Message;
                if (!result.Success && !IsAdbAvailable)
                {
                    ServiceStatus = "ADB Not Found";
                }
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    [RelayCommand]
    private async Task StartServerAsync(CancellationToken cancellationToken)
    {
        IsBusy = true;
        HasError = false;
        StatusMessage = "Starting ADB server...";

        try
        {
            var result = await _adbService.StartServerAsync(cancellationToken).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                ServerStatus = result.IsServerRunning ? "Running" : "Stopped";
                HasError = !result.Success;
                StatusMessage = result.Message;
            });

            if (result.Success)
            {
                await RefreshDevicesAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    [RelayCommand]
    private async Task StopServerAsync(CancellationToken cancellationToken)
    {
        if (_confirmationService is not null)
        {
            var confirmed = _confirmationService.Confirm(
                "Stop ADB Server",
                "Are you sure you want to stop the ADB server? Active ADB device sessions will be disconnected.");
            if (!confirmed)
            {
                return;
            }
        }

        IsBusy = true;
        HasError = false;
        StatusMessage = "Stopping ADB server...";

        try
        {
            var result = await _adbService.StopServerAsync(cancellationToken).ConfigureAwait(false);
            _dispatcher.Invoke(() =>
            {
                ServerStatus = result.IsServerRunning ? "Running" : "Stopped";
                HasError = !result.Success;
                StatusMessage = result.Message;
                if (result.Success)
                {
                    Devices.Clear();
                    ConnectedDeviceCount = 0;
                    HasDevices = false;
                    SelectedDevice = null;
                }
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }
}
