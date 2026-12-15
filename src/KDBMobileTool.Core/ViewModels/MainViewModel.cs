using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IUnifiedDeviceMonitorService _unifiedMonitor;
    private readonly bool _ownsUnifiedMonitor;
    private readonly IDispatcherService _dispatcher;
    private readonly IAppLogger _logger;
    private readonly IFilePickerService? _filePicker;
    private readonly IDiagnosticReportService? _reportService;
    private readonly ISerialPortDetector? _serialPortDetector;
    private readonly IDeviceIntelligenceService _intelligenceService;
    private bool _disposed;

    [ObservableProperty]
    private NavigationSection _currentSection = NavigationSection.Dashboard;

    [ObservableProperty]
    private object _currentViewModel;

    [ObservableProperty]
    private BrandProfile _selectedBrand = BrandCatalog.All[0];

    [ObservableProperty]
    private UnifiedDeviceInfo? _selectedDevice;

    [ObservableProperty]
    private DeviceIntelligenceResult _selectedDeviceIntelligence = new();

    [ObservableProperty]
    private string _connectionStatusText = "No Mobile Device";

    [ObservableProperty]
    private bool _isDeviceConnected;

    [ObservableProperty]
    private bool _hasConnectionError;

    [ObservableProperty]
    private string _activeModuleTitle = "Device Overview";

    [ObservableProperty]
    private string _activeModuleStatus = "Active";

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
        IFilePickerService? filePicker = null,
        IConfirmationService? confirmationService = null,
        IUnifiedDeviceMonitorService? unifiedMonitor = null,
        IDriverInspectionService? driverInspectionService = null,
        IClipboardService? clipboardService = null,
        IManufacturerModuleRegistry? moduleRegistry = null,
        IDiagnosticReportService? reportService = null,
        ISerialPortDetector? serialPortDetector = null,
        IDeviceIntelligenceService? intelligenceService = null,
        IDiagnosticRuleEngine? ruleEngine = null,
        IDiagnosticHistoryService? historyService = null,
        IFirmwarePackageInspector? firmwareInspector = null,
        IFirmwareCompatibilityValidator? compatibilityValidator = null,
        IServicingPreflightGuard? preflightGuard = null)
    {
        _deviceManager = deviceManager;
        _dispatcher = dispatcher;
        _logger = logger;
        _filePicker = filePicker;
        _reportService = reportService;
        _serialPortDetector = serialPortDetector;
        _intelligenceService = intelligenceService ?? new DeviceIntelligenceService(moduleRegistry, logger);

        if (unifiedMonitor is null)
        {
            _unifiedMonitor = new UnifiedDeviceMonitorService(
                deviceManager,
                adbService,
                fastbootService,
                logger,
                driverInspectionService: driverInspectionService,
                serialPortDetector: serialPortDetector);
            _ownsUnifiedMonitor = true;
        }
        else
        {
            _unifiedMonitor = unifiedMonitor;
            _ownsUnifiedMonitor = false;
        }

        ApplicationVersion = settingsService.Current.Version;
        OwnerName = settingsService.Current.OwnerName;
        Brands = BrandCatalog.All;

        var resolvedRegistry = moduleRegistry ?? new ManufacturerModuleRegistry(Array.Empty<IManufacturerModule>());
        var resolvedRuleEngine = ruleEngine ?? new DiagnosticRuleEngine(_intelligenceService, resolvedRegistry, logger);
        var resolvedHistory = historyService ?? new KDBMobileTool.Core.Services.InMemoryDiagnosticHistoryFallback();

        DashboardViewModel = new DashboardViewModel(
            deviceManager,
            adbService,
            fastbootService,
            logger,
            dispatcher,
            Navigate,
            _unifiedMonitor,
            ExportDiagnosticReportForDeviceAsync,
            _intelligenceService);
        DeviceManagerViewModel = new DeviceManagerViewModel(
            deviceManager,
            dispatcher,
            _unifiedMonitor,
            ExportDiagnosticReportForDeviceAsync,
            _intelligenceService);
        LogsViewModel = new LogsViewModel(logger, dispatcher);
        SettingsViewModel = new SettingsViewModel(settingsService, deviceManager, logger, filePicker);
        AboutViewModel = new AboutViewModel(settingsService);
        BrandWorkspaceViewModel = new BrandWorkspaceViewModel(
            logger,
            filePicker,
            moduleRegistry,
            adbService,
            fastbootService,
            driverInspectionService,
            dispatcher,
            ExportDiagnosticReportForDeviceAsync,
            _intelligenceService,
            firmwareInspector,
            compatibilityValidator ?? new FirmwareCompatibilityValidator(),
            preflightGuard ?? new ServicingPreflightGuard(new InMemoryServicingAuditFallback(), logger));
        AdbWorkspaceViewModel = new AdbWorkspaceViewModel(adbService, dispatcher, confirmationService);
        FastbootWorkspaceViewModel = new FastbootWorkspaceViewModel(fastbootService, dispatcher);
        ConfigurationViewModel = new ConfigurationViewModel(settingsService);
        DriversViewModel = new DriversViewModel(driverInspectionService, dispatcher, clipboardService, filePicker, logger);
        DiagnosticsViewModel = new DiagnosticsViewModel(
            resolvedRuleEngine,
            resolvedHistory,
            dispatcher,
            logger,
            _unifiedMonitor,
            ExportDiagnosticReportWithSessionAsync);

        _currentViewModel = DashboardViewModel;

        _unifiedMonitor.DevicesChanged += OnDevicesChanged;
        _unifiedMonitor.ErrorOccurred += OnErrorOccurred;
        SyncConnectionStatus();
    }

    public IReadOnlyList<BrandProfile> Brands { get; }
    public ObservableCollection<UnifiedDeviceInfo> ConnectedDevices { get; } = [];

    public DashboardViewModel DashboardViewModel { get; }
    public DeviceManagerViewModel DeviceManagerViewModel { get; }
    public LogsViewModel LogsViewModel { get; }
    public SettingsViewModel SettingsViewModel { get; }
    public AboutViewModel AboutViewModel { get; }
    public BrandWorkspaceViewModel BrandWorkspaceViewModel { get; }
    public AdbWorkspaceViewModel AdbWorkspaceViewModel { get; }
    public FastbootWorkspaceViewModel FastbootWorkspaceViewModel { get; }
    public ConfigurationViewModel ConfigurationViewModel { get; }
    public DriversViewModel DriversViewModel { get; }
    public DiagnosticsViewModel DiagnosticsViewModel { get; }

    public string ApplicationVersion { get; }
    public string OwnerName { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _logger.LogInfo("App", "Initializing KDB MOBILE TOOL v1.0.2 workstation.");
        _deviceManager.StartMonitoring();
        _unifiedMonitor.Start();
        await DashboardViewModel.LoadProtocolStatusesAsync(cancellationToken).ConfigureAwait(false);
        await AdbWorkspaceViewModel.InitializeAsync(cancellationToken).ConfigureAwait(false);
        await FastbootWorkspaceViewModel.InitializeAsync(cancellationToken).ConfigureAwait(false);
        await DriversViewModel.ScanDriversCommand.ExecuteAsync(null).ConfigureAwait(false);
        await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
        await _unifiedMonitor.RefreshAsync(cancellationToken).ConfigureAwait(false);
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
                ActiveModuleStatus = "Active";
                ActiveModuleDescription = "Compact mobile device overview, USB monitoring status, and recent logs.";
                break;
            case NavigationSection.Diagnostics:
                CurrentViewModel = DiagnosticsViewModel;
                ActiveModuleTitle = "Diagnostics";
                ActiveModuleStatus = "Active (Read-Only)";
                ActiveModuleDescription = "Modular diagnostic rule engine, live health checks, and local session history.";
                break;
            case NavigationSection.Adb:
                CurrentViewModel = AdbWorkspaceViewModel;
                ActiveModuleTitle = "ADB Transport";
                ActiveModuleStatus = AdbWorkspaceViewModel.ServiceStatus;
                ActiveModuleDescription = "Read-only ADB device detection, authorization status, and device properties.";
                break;
            case NavigationSection.Fastboot:
                CurrentViewModel = FastbootWorkspaceViewModel;
                ActiveModuleTitle = "Fastboot Transport";
                ActiveModuleStatus = FastbootWorkspaceViewModel.ServiceStatus;
                ActiveModuleDescription = "Read-only Fastboot bootloader detection and variable inspection.";
                break;
            case NavigationSection.DeviceManager:
                CurrentViewModel = DeviceManagerViewModel;
                ActiveModuleTitle = "Device Manager";
                ActiveModuleStatus = "Active";
                ActiveModuleDescription = "Verified mobile USB endpoints with optional All USB Hardware diagnostics.";
                break;
            case NavigationSection.Configuration:
                CurrentViewModel = ConfigurationViewModel;
                ActiveModuleTitle = "Configuration";
                ActiveModuleStatus = "Active";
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
                ActiveModuleStatus = "Active";
                ActiveModuleDescription = "Structured file and in-memory diagnostic event log.";
                break;
            case NavigationSection.Settings:
                CurrentViewModel = SettingsViewModel;
                ActiveModuleTitle = "Settings";
                ActiveModuleStatus = "Active (Persistent)";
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
                ActiveModuleStatus = BrandWorkspaceViewModel.ActiveModule is not null
                    ? "Active (Read-Only)"
                    : SelectedBrand.ModuleStatus;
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
    private async Task RefreshAllDevicesAsync(CancellationToken cancellationToken)
    {
        await _deviceManager.RefreshAsync(cancellationToken).ConfigureAwait(false);
        await _unifiedMonitor.RefreshAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task ExportDiagnosticReportForDeviceAsync(UnifiedDeviceInfo? targetDevice, CancellationToken cancellationToken) =>
        ExportDiagnosticReportWithSessionAsync(targetDevice, DiagnosticsViewModel.CurrentSession, cancellationToken);

    private async Task ExportDiagnosticReportWithSessionAsync(
        UnifiedDeviceInfo? targetDevice,
        DiagnosticSessionSummary? session,
        CancellationToken cancellationToken)
    {
        if (_reportService is null || _filePicker is null)
        {
            return;
        }

        var device = targetDevice ?? SelectedDevice;
        var baseName = device is not null && device.SerialNumber != "Unknown"
            ? $"kdb-diagnostic-{device.SerialNumber}-{DateTime.Now:yyyyMMdd-HHmmss}"
            : $"kdb-diagnostic-{DateTime.Now:yyyyMMdd-HHmmss}";

        var savePath = _filePicker.PickSaveReportFile(baseName);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            return;
        }

        try
        {
            IReadOnlyList<SerialPortInfo> ports = _serialPortDetector is not null
                ? await _serialPortDetector.EnumeratePortsAsync(cancellationToken).ConfigureAwait(false)
                : Array.Empty<SerialPortInfo>();

            var report = _reportService.BuildReport(
                device,
                ports,
                diagnosticSession: session,
                inspectedFirmware: BrandWorkspaceViewModel.InspectedFirmware,
                firmwareCompatibility: BrandWorkspaceViewModel.InspectedFirmware is not null
                    ? BrandWorkspaceViewModel.CompatibilityResult
                    : null);
            var content = savePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? _reportService.FormatAsJson(report)
                : _reportService.FormatAsMarkdown(report);

            await File.WriteAllTextAsync(savePath, content, cancellationToken).ConfigureAwait(false);
            _logger.LogInfo("Report", $"Exported diagnostic report to '{Path.GetFileName(savePath)}'.");
            _dispatcher.Invoke(() => OperationStatusText = $"Diagnostic report exported: {Path.GetFileName(savePath)}");
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Report", "Diagnostic report export cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError("Report", "Failed to export diagnostic report.", ex);
            _dispatcher.Invoke(() => OperationStatusText = $"Report export failed: {ex.Message}");
        }
    }

    partial void OnSelectedDeviceChanged(UnifiedDeviceInfo? value)
    {
        BrandWorkspaceViewModel.ConnectedDevice = value;
        SelectedDeviceIntelligence = _intelligenceService.Analyze(value);
    }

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
        var previousId = SelectedDevice?.StableId;
        var devices = _unifiedMonitor.Devices;

        ConnectedDevices.Clear();
        foreach (var d in devices)
        {
            ConnectedDevices.Add(d);
        }

        SelectedDevice = !string.IsNullOrWhiteSpace(previousId)
            ? ConnectedDevices.FirstOrDefault(d => d.StableId.Equals(previousId, StringComparison.OrdinalIgnoreCase))
              ?? ConnectedDevices.FirstOrDefault()
            : ConnectedDevices.FirstOrDefault();

        BrandWorkspaceViewModel.ConnectedDevice = SelectedDevice;
        SelectedDeviceIntelligence = _intelligenceService.Analyze(SelectedDevice);

        var count = devices.Count;
        var error = _unifiedMonitor.LastError ?? _deviceManager.LastError;
        HasConnectionError = !string.IsNullOrWhiteSpace(error);

        if (HasConnectionError)
        {
            IsDeviceConnected = false;
            ConnectionStatusText = "USB Error";
            OperationStatusText = error ?? "USB detection error";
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
            ? $"Connected: {SelectedDevice?.DisplayName ?? "Mobile Device"} ({SelectedDevice?.ConnectionModeDisplay})"
            : "Ready — No Mobile Device Connected";
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _unifiedMonitor.DevicesChanged -= OnDevicesChanged;
        _unifiedMonitor.ErrorOccurred -= OnErrorOccurred;
        if (_ownsUnifiedMonitor)
        {
            _unifiedMonitor.Dispose();
        }

        DashboardViewModel.Dispose();
        DeviceManagerViewModel.Dispose();
        DiagnosticsViewModel.Dispose();
        LogsViewModel.Dispose();
    }
}
