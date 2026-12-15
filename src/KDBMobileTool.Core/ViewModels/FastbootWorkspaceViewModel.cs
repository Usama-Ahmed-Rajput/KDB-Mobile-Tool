using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class FastbootWorkspaceViewModel : ObservableObject
{
    private readonly IFastbootService _fastbootService;
    private readonly IDispatcherService _dispatcher;

    [ObservableProperty]
    private string _serviceStatus = "Checking...";

    [ObservableProperty]
    private string _executablePathDisplay = "Not detected";

    [ObservableProperty]
    private string _versionDisplay = "Unknown";

    [ObservableProperty]
    private int _connectedDeviceCount;

    [ObservableProperty]
    private bool _isFastbootAvailable;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _hasDevices;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _statusMessage = "Initializing Fastboot workspace...";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadDeviceInfoCommand))]
    private FastbootDeviceInfo? _selectedDevice;

    public FastbootWorkspaceViewModel(
        IFastbootService fastbootService,
        IDispatcherService dispatcher)
    {
        _fastbootService = fastbootService ?? throw new ArgumentNullException(nameof(fastbootService));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
    }

    public ObservableCollection<FastbootDeviceInfo> Devices { get; } = [];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var versionInfo = await _fastbootService.GetVersionAsync(cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(() =>
        {
            IsFastbootAvailable = versionInfo.IsInstalled;
            ExecutablePathDisplay = versionInfo.ExecutablePath ?? "Not installed";
            VersionDisplay = versionInfo.VersionText;

            if (!versionInfo.IsInstalled)
            {
                ServiceStatus = "Fastboot Not Found";
                HasError = true;
                StatusMessage = versionInfo.ErrorMessage
                    ?? "fastboot.exe not found. Configure the path in Settings or install Android Platform-Tools.";
            }
            else
            {
                ServiceStatus = "Ready";
                HasError = false;
                StatusMessage = "Fastboot executable detected.";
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
        StatusMessage = "Scanning Fastboot devices...";

        try
        {
            var result = await _fastbootService.EnumerateDevicesAsync(fetchDetails: false, cancellationToken)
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
                HasError = !result.Success;
                StatusMessage = result.Message;
                if (!result.Success && !IsFastbootAvailable)
                {
                    ServiceStatus = "Fastboot Not Found";
                }
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsBusy = false);
        }
    }

    private bool CanReadDeviceInfo() => SelectedDevice is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanReadDeviceInfo))]
    private async Task ReadDeviceInfoAsync(CancellationToken cancellationToken)
    {
        var target = SelectedDevice;
        if (target is null)
        {
            return;
        }

        IsBusy = true;
        HasError = false;
        StatusMessage = $"Reading bootloader variables for {target.Serial}...";

        try
        {
            var updated = await _fastbootService.ReadDeviceInfoAsync(target.Serial, cancellationToken)
                .ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                if (updated is null)
                {
                    HasError = true;
                    StatusMessage = $"Device '{target.Serial}' disconnected or did not respond to Fastboot getvar.";
                    return;
                }

                var index = -1;
                for (var i = 0; i < Devices.Count; i++)
                {
                    if (Devices[i].Serial.Equals(updated.Serial, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }

                if (index >= 0)
                {
                    Devices[index] = updated;
                    SelectedDevice = updated;
                }

                StatusMessage = $"Bootloader variables read for {updated.Serial}.";
            });
        }
        finally
        {
            _dispatcher.Invoke(() =>
            {
                IsBusy = false;
                ReadDeviceInfoCommand.NotifyCanExecuteChanged();
            });
        }
    }
}
