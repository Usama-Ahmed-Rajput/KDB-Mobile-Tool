using System.Collections.ObjectModel;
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
    private BrandProfile _selectedBrand = BrandCatalog.All[0];

    [ObservableProperty]
    private UsbDeviceInfo? _selectedDevice;

    [ObservableProperty]
    private string _connectionStatusText = "No Mobile Device";

    [ObservableProperty]
    private bool _isDeviceConnected;

    [ObservableProperty]
    private bool _hasConnectionError;

    [ObservableProperty]
    private string _activeModuleTitle = "Device Overview";

    [ObservableProperty]
    private string _activeModuleStatus = "Active (Phase 1.4)";

    [ObservableProperty]
    private string _activeModuleDescription = "Real-time mobile USB detection and workstation readiness.";

    [ObservableProperty]
    private string _operationStatusText = "Ready — USB Monitoring Active";

    [ObservableProperty]
    private double _operationProgress;

    public MainViewModel(
        IDeviceManagerService deviceManager,
        IAdbService adbService,
        IFastbootService fastbootService,
        ISettingsService settingsService,
        IDispatcherService dispatcher,
        IAppLogger logger,
        IFilePickerService? filePicker = null)
    {
        _deviceManager = deviceManager;
        _dispatcher = dispatcher;
        _logger = logger;

        ApplicationVersion = settingsService.Current.Version;
        OwnerName = settingsService.Current.OwnerName;
        Brands = BrandCatalog.All;

        DashboardViewModel = new DashboardViewModel(
            deviceManager,
            adbService,
            fastbootService,
            logger,
            dispatcher,
            Navigate);
        DeviceManagerViewModel = new DeviceManagerViewModel(deviceManager, dispatcher);
        LogsViewModel = new LogsViewModel(logger, dispatcher);
        SettingsViewModel = new SettingsViewModel(settingsService, deviceManager, logger, filePicker);
        AboutViewModel = new AboutViewModel(settingsService);
        BrandWorkspaceViewModel = new BrandWorkspaceViewModel(logger, filePicker);
        AdbWorkspaceViewModel = new ProtocolWorkspaceViewModel(
            "ADB",
            "Android Debug Bridge transport workspace. Device communication commands will be enabled in Phase 2.");
        FastbootWorkspaceViewModel = new ProtocolWorkspaceViewModel(
            "Fastboot",
            "Bootloader / Fastboot transport workspace. Bootloader diagnostics will be enabled in Phase 2.");
        ConfigurationViewModel = new ConfigurationViewModel(settingsService);
        DriversViewModel = new DriversViewModel(deviceManager, dispatcher);

        _currentViewModel = DashboardViewModel;

        _deviceManager.DevicesChanged += OnDevicesChanged;
        _deviceManager.ErrorOccurred += OnErrorOccurred;
        SyncConnectionStatus();
    }

    public IReadOnlyList<BrandProfile> Brands { get; }
    public ObservableCollection<UsbDeviceInfo> ConnectedDevices { get; } = [];

    public DashboardViewModel DashboardViewModel { get; }
    public DeviceManagerViewModel DeviceManagerViewModel { get; }
    public LogsViewModel LogsViewModel { get; }
    public SettingsViewModel SettingsViewModel { get; }
    public AboutViewModel AboutViewModel { get; }
    public BrandWorkspaceViewModel BrandWorkspaceViewModel { get; }
    public ProtocolWorkspaceViewModel AdbWorkspaceViewModel { get; }
    public ProtocolWorkspaceViewModel FastbootWorkspaceViewModel { get; }
    public ConfigurationViewModel ConfigurationViewModel { get; }
    public DriversViewModel DriversViewModel { get; }

    public string ApplicationVersion { get; }
    public string OwnerName { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("App", "Initializing KDB MOBILE TOOL v1.0.2 workstation.");
        _deviceManager.StartMonitoring();
        await DashboardViewModel.LoadProtocolStatusesAsync(cancellationToken).ConfigureAwait(false);
        AdbWorkspaceViewModel.StatusInfo = DashboardViewModel.AdbStatus;
        FastbootWorkspaceViewModel.StatusInfo = DashboardViewModel.FastbootStatus;
        await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private void Navigate(NavigationSection section)
    {
        CurrentSection = section;
        switch (section)
        {
            case NavigationSection.Dashboard:
                CurrentViewModel = DashboardViewModel;
                ActiveModuleTitle = "Dashboard";
                ActiveModuleStatus = "Active (Phase 1.4)";
                ActiveModuleDescription = "Compact mobile device overview, USB monitoring status, and recent logs.";
                break;
            case NavigationSection.Adb:
                CurrentViewModel = AdbWorkspaceViewModel;
                ActiveModuleTitle = "ADB Transport";
                ActiveModuleStatus = "Coming in a future phase";
                ActiveModuleDescription = AdbWorkspaceViewModel.Description;
                break;
            case NavigationSection.Fastboot:
                CurrentViewModel = FastbootWorkspaceViewModel;
                ActiveModuleTitle = "Fastboot Transport";
                ActiveModuleStatus = "Coming in a future phase";
                ActiveModuleDescription = FastbootWorkspaceViewModel.Description;
                break;
            case NavigationSection.DeviceManager:
                CurrentViewModel = DeviceManagerViewModel;
                ActiveModuleTitle = "Device Manager";
                ActiveModuleStatus = "Active (Phase 1.2)";
                ActiveModuleDescription = "Verified mobile USB endpoints with optional All USB Hardware diagnostics.";
                break;
            case NavigationSection.Configuration:
                CurrentViewModel = ConfigurationViewModel;
                ActiveModuleTitle = "Configuration";
                ActiveModuleStatus = "Active (Phase 1.2)";
                ActiveModuleDescription = "Workstation USB classification rules and protocol readiness.";
                break;
            case NavigationSection.Drivers:
                CurrentViewModel = DriversViewModel;
                ActiveModuleTitle = "Drivers";
                ActiveModuleStatus = "Active (Read-Only)";
                ActiveModuleDescription = "Inspects Windows USB driver services reported for connected mobile devices.";
                break;
            case NavigationSection.Logs:
                CurrentViewModel = LogsViewModel;
                ActiveModuleTitle = "Logs";
                ActiveModuleStatus = "Active (Phase 1.2)";
                ActiveModuleDescription = "Structured file and in-memory diagnostic event log.";
                break;
            case NavigationSection.Settings:
                CurrentViewModel = SettingsViewModel;
                ActiveModuleTitle = "Settings";
                ActiveModuleStatus = "Active (Session)";
                ActiveModuleDescription = "USB detection preferences, application info, and log directory.";
                break;
            case NavigationSection.About:
                CurrentViewModel = AboutViewModel;
                ActiveModuleTitle = "About";
                ActiveModuleStatus = "KDB MOBILE TOOL";
                ActiveModuleDescription = "Product version, phase scope, and developer information.";
                break;
            case NavigationSection.BrandWorkspace:
                CurrentViewModel = BrandWorkspaceViewModel;
                ActiveModuleTitle = $"{SelectedBrand.DisplayName} Module";
                ActiveModuleStatus = SelectedBrand.ModuleStatus;
                ActiveModuleDescription = SelectedBrand.Description;
                break;
            default:
                CurrentViewModel = DashboardViewModel;
                break;
        }
    }

    [RelayCommand]
    private void SelectBrand(BrandProfile? brand)
    {
        if (brand is null)
        {
            return;
        }

        SelectedBrand = brand;
        BrandWorkspaceViewModel.SelectedBrand = brand;
        Navigate(NavigationSection.BrandWorkspace);
    }

    [RelayCommand]
    private void OpenSettings() => Navigate(NavigationSection.Settings);

    [RelayCommand]
    private void OpenAbout() => Navigate(NavigationSection.About);

    [RelayCommand]
    private Task RefreshAllDevicesAsync(CancellationToken cancellationToken) =>
        _deviceManager.RefreshAsync(cancellationToken);

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(SyncConnectionStatus);

    private void OnErrorOccurred(object? sender, string message) =>
        _dispatcher.Invoke(() =>
        {
            HasConnectionError = true;
            IsDeviceConnected = false;
            ConnectionStatusText = "USB Error";
            OperationStatusText = message;
        });

    private void SyncConnectionStatus()
    {
        var previousId = SelectedDevice?.DeviceId;
        var devices = _deviceManager.ConnectedDevices;

        ConnectedDevices.Clear();
        foreach (var d in devices)
        {
            ConnectedDevices.Add(d);
        }

        SelectedDevice = !string.IsNullOrWhiteSpace(previousId)
            ? ConnectedDevices.FirstOrDefault(d => d.DeviceId.Equals(previousId, StringComparison.OrdinalIgnoreCase))
              ?? ConnectedDevices.FirstOrDefault()
            : ConnectedDevices.FirstOrDefault();

        var count = devices.Count;
        HasConnectionError = !string.IsNullOrWhiteSpace(_deviceManager.LastError);

        if (HasConnectionError)
        {
            IsDeviceConnected = false;
            ConnectionStatusText = "USB Error";
            OperationStatusText = _deviceManager.LastError ?? "USB detection error";
            return;
        }

        IsDeviceConnected = count > 0;
        ConnectionStatusText = count switch
        {
            0 => "No Mobile Device",
            1 => "1 Mobile Device",
            _ => $"{count} Mobile Devices"
        };
        OperationStatusText = count > 0
            ? $"Connected: {SelectedDevice?.Name ?? "Mobile Device"} ({SelectedDevice?.InterfaceClassification})"
            : "Ready — No Mobile Device Connected";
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
        DriversViewModel.Dispose();
    }
}
