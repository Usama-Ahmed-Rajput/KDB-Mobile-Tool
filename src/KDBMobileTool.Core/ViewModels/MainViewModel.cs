using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IDispatcherService _dispatcher;
    private readonly IAppLogger _logger;
    private bool _disposed;

    [ObservableProperty]
    private NavigationSection _currentSection = NavigationSection.Dashboard;

    [ObservableProperty]
    private object _currentViewModel;

    [ObservableProperty]
    private string _connectionStatusText = "No USB Devices";

    [ObservableProperty]
    private bool _isDeviceConnected;

    [ObservableProperty]
    private bool _hasConnectionError;

    public MainViewModel(
        IDeviceManagerService deviceManager,
        IAdbService adbService,
        IFastbootService fastbootService,
        ISettingsService settingsService,
        IDispatcherService dispatcher,
        IAppLogger logger)
    {
        _deviceManager = deviceManager;
        _dispatcher = dispatcher;
        _logger = logger;

        ApplicationVersion = settingsService.Current.Version;

        DashboardViewModel = new DashboardViewModel(
            deviceManager,
            adbService,
            fastbootService,
            logger,
            dispatcher,
            Navigate);
        DeviceManagerViewModel = new DeviceManagerViewModel(deviceManager, dispatcher);
        LogsViewModel = new LogsViewModel(logger, dispatcher);
        SettingsViewModel = new SettingsViewModel(settingsService, deviceManager, logger);
        AboutViewModel = new AboutViewModel(settingsService);

        _currentViewModel = DashboardViewModel;

        _deviceManager.DevicesChanged += OnDevicesChanged;
        _deviceManager.ErrorOccurred += OnErrorOccurred;
        SyncConnectionStatus();
    }

    public DashboardViewModel DashboardViewModel { get; }
    public DeviceManagerViewModel DeviceManagerViewModel { get; }
    public LogsViewModel LogsViewModel { get; }
    public SettingsViewModel SettingsViewModel { get; }
    public AboutViewModel AboutViewModel { get; }

    public string ApplicationVersion { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("App", "Initializing KDB MOBILE TOOL Phase 1 workspace.");
        _deviceManager.StartMonitoring();
        await DashboardViewModel.LoadProtocolStatusesAsync(cancellationToken).ConfigureAwait(false);
        await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private void Navigate(NavigationSection section)
    {
        CurrentSection = section;
        CurrentViewModel = section switch
        {
            NavigationSection.Dashboard => DashboardViewModel,
            NavigationSection.DeviceManager => DeviceManagerViewModel,
            NavigationSection.Logs => LogsViewModel,
            NavigationSection.Settings => SettingsViewModel,
            NavigationSection.About => AboutViewModel,
            _ => DashboardViewModel
        };
    }

    [RelayCommand]
    private void OpenSettings() => Navigate(NavigationSection.Settings);

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(SyncConnectionStatus);

    private void OnErrorOccurred(object? sender, string message) =>
        _dispatcher.Invoke(() =>
        {
            HasConnectionError = true;
            IsDeviceConnected = false;
            ConnectionStatusText = "USB Error";
        });

    private void SyncConnectionStatus()
    {
        var count = _deviceManager.ConnectedDevices.Count;
        HasConnectionError = !string.IsNullOrWhiteSpace(_deviceManager.LastError);

        if (HasConnectionError)
        {
            IsDeviceConnected = false;
            ConnectionStatusText = "USB Error";
            return;
        }

        IsDeviceConnected = count > 0;
        ConnectionStatusText = count switch
        {
            0 => "No USB Devices",
            1 => "1 USB Device",
            _ => $"{count} USB Devices"
        };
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
        DashboardViewModel.Dispose();
        DeviceManagerViewModel.Dispose();
        LogsViewModel.Dispose();
    }
}
