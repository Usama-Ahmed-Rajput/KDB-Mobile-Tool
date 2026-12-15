using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class BrandWorkspaceViewModel : ObservableObject
{
    private readonly IManufacturerModuleRegistry? _registry;
    private readonly IAdbService? _adbService;
    private readonly IFastbootService? _fastbootService;
    private readonly IDriverInspectionService? _driverService;
    private readonly IDispatcherService? _dispatcher;
    private readonly IFilePickerService? _filePicker;
    private readonly Func<UnifiedDeviceInfo?, CancellationToken, Task>? _exportReportHandler;
    private readonly IDeviceIntelligenceService _intelligenceService;
    private readonly IFirmwarePackageInspector? _firmwareInspector;
    private readonly IFirmwareCompatibilityValidator _compatibilityValidator;
    private readonly IServicingPreflightGuard? _preflightGuard;
    private readonly IAppLogger _logger;

    [ObservableProperty]
    private BrandProfile _selectedBrand = BrandCatalog.All[0];

    [ObservableProperty]
    private IManufacturerModule? _activeModule;

    [ObservableProperty]
    private UnifiedDeviceInfo? _connectedDevice;

    [ObservableProperty]
    private string _deviceMatchStatus = "No mobile device connected.";

    [ObservableProperty]
    private string _deviceChipsetSummary = "Chipset: Unknown • COM Port: None";

    [ObservableProperty]
    private DeviceIntelligenceResult _deviceIntelligence = new();

    [ObservableProperty]
    private FirmwarePackageMetadata? _inspectedFirmware;

    [ObservableProperty]
    private CompatibilityCheckResult _compatibilityResult = new()
    {
        Verdict = CompatibilityVerdict.InsufficientData,
        Explanation = "Select and inspect a firmware package to validate device compatibility."
    };

    [ObservableProperty]
    private bool _isInspectingFirmware;

    [ObservableProperty]
    private string _selectedFirmwareFileName = "No firmware package selected";

    [ObservableProperty]
    private ServicingPreflightResult? _preflightResult;

    [ObservableProperty]
    private string _preflightSummaryText = "Run Preflight to verify device lock, driver health, and firmware gates.";

    [ObservableProperty]
    private string _supportedFamiliesDisplay = string.Empty;

    [ObservableProperty]
    private string _selectedFirmwarePath = "No firmware package selected";

    [ObservableProperty]
    private bool _hasFirmwareSelected;

    [ObservableProperty]
    private string _diagnosticResultMessage = "Select a read-only diagnostic when a compatible device is connected.";

    [ObservableProperty]
    private bool _isRunningDiagnostic;

    public BrandWorkspaceViewModel(
        IAppLogger logger,
        IFilePickerService? filePicker = null,
        IManufacturerModuleRegistry? registry = null,
        IAdbService? adbService = null,
        IFastbootService? fastbootService = null,
        IDriverInspectionService? driverService = null,
        IDispatcherService? dispatcher = null,
        Func<UnifiedDeviceInfo?, CancellationToken, Task>? exportReportHandler = null,
        IDeviceIntelligenceService? intelligenceService = null,
        IFirmwarePackageInspector? firmwareInspector = null,
        IFirmwareCompatibilityValidator? compatibilityValidator = null,
        IServicingPreflightGuard? preflightGuard = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _filePicker = filePicker;
        _registry = registry;
        _adbService = adbService;
        _fastbootService = fastbootService;
        _driverService = driverService;
        _dispatcher = dispatcher;
        _exportReportHandler = exportReportHandler;
        _intelligenceService = intelligenceService ?? new DeviceIntelligenceService(registry, logger);
        _firmwareInspector = firmwareInspector;
        _compatibilityValidator = compatibilityValidator ?? new FirmwareCompatibilityValidator();
        _preflightGuard = preflightGuard;

        LoadModuleForBrand(SelectedBrand);
    }

    public ObservableCollection<ManufacturerProtocolSupport> Protocols { get; } = [];
    public ObservableCollection<ManufacturerCapability> AvailableCapabilities { get; } = [];
    public ObservableCollection<ManufacturerCapability> UnavailableCapabilities { get; } = [];

    public bool IsServicingEnabled => false;
    public string FuturePhaseNotice => "Firmware flashing & destructive servicing are disabled in Phase 2 (Phase 3+).";

    partial void OnSelectedBrandChanged(BrandProfile value) =>
        LoadModuleForBrand(value);

    partial void OnConnectedDeviceChanged(UnifiedDeviceInfo? value) =>
        UpdateDeviceContext(value);

    [RelayCommand]
    private Task ExportDiagnosticReportAsync(CancellationToken cancellationToken) =>
        _exportReportHandler is not null
            ? _exportReportHandler(ConnectedDevice, cancellationToken)
            : Task.CompletedTask;

    [RelayCommand]
    private async Task SelectFirmwareAsync(CancellationToken cancellationToken)
    {
        var path = _filePicker?.PickFirmwareFile();
        if (!string.IsNullOrWhiteSpace(path))
        {
            SelectedFirmwarePath = path;
            SelectedFirmwareFileName = Path.GetFileName(path);
            HasFirmwareSelected = true;
            _logger.LogInfo("Workspace", $"Selected firmware package for inspection ({SelectedBrand.DisplayName}): {SelectedFirmwareFileName}");
            await InspectFirmwareAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    [RelayCommand]
    private void SelectFirmwareFile()
    {
        var path = _filePicker?.PickFirmwareFile();
        if (!string.IsNullOrWhiteSpace(path))
        {
            SelectedFirmwarePath = path;
            SelectedFirmwareFileName = Path.GetFileName(path);
            HasFirmwareSelected = true;
            _logger.LogInfo("Workspace", $"Selected firmware path for preparation ({SelectedBrand.DisplayName}): {SelectedFirmwareFileName}");
            _ = InspectFirmwareAsync(CancellationToken.None);
        }
    }

    [RelayCommand]
    private async Task InspectFirmwareAsync(CancellationToken cancellationToken)
    {
        if (!HasFirmwareSelected || string.IsNullOrWhiteSpace(SelectedFirmwarePath) || _firmwareInspector is null)
        {
            return;
        }

        IsInspectingFirmware = true;
        try
        {
            var metadata = await _firmwareInspector.InspectAsync(SelectedFirmwarePath, cancellationToken).ConfigureAwait(false);
            _dispatcher?.Invoke(() =>
            {
                InspectedFirmware = metadata;
                ValidateCompatibility();
            });
            if (_dispatcher is null)
            {
                InspectedFirmware = metadata;
                ValidateCompatibility();
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Firmware", "Firmware inspection cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError("Firmware", "Firmware inspection failed.", ex);
        }
        finally
        {
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(() => IsInspectingFirmware = false);
            }
            else
            {
                IsInspectingFirmware = false;
            }
        }
    }

    [RelayCommand]
    private void ValidateCompatibility()
    {
        CompatibilityResult = _compatibilityValidator.Validate(InspectedFirmware, ConnectedDevice, DeviceIntelligence);
    }

    [RelayCommand]
    private async Task RunPreflightCheckAsync(CancellationToken cancellationToken)
    {
        if (_preflightGuard is null)
        {
            return;
        }

        try
        {
            var request = new ServicingPreflightRequest(
                $"{SelectedBrand.DisplayName} Servicing Preflight",
                ConnectedDevice,
                DeviceIntelligence,
                InspectedFirmware,
                InspectedFirmware is not null ? CompatibilityResult : null,
                IsReadOnlyOperation: true);

            var result = await _preflightGuard.EvaluateAsync(request, cancellationToken).ConfigureAwait(false);
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(() =>
                {
                    PreflightResult = result;
                    PreflightSummaryText = result.Summary;
                });
            }
            else
            {
                PreflightResult = result;
                PreflightSummaryText = result.Summary;
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Preflight", "Preflight evaluation cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError("Preflight", "Preflight evaluation failed.", ex);
        }
    }

    [RelayCommand]
    private void ClearFirmware()
    {
        SelectedFirmwarePath = "No firmware package selected";
        SelectedFirmwareFileName = "No firmware package selected";
        HasFirmwareSelected = false;
        InspectedFirmware = null;
        CompatibilityResult = new CompatibilityCheckResult
        {
            Verdict = CompatibilityVerdict.InsufficientData,
            Explanation = "Select and inspect a firmware package to validate device compatibility."
        };
    }

    [RelayCommand]
    private void ClearFirmwareFile() => ClearFirmware();

    [RelayCommand]
    private async Task RunDiagnosticAsync(ManufacturerCapability? capability, CancellationToken cancellationToken)
    {
        if (capability is null || !capability.IsActionAvailable)
        {
            return;
        }

        IsRunningDiagnostic = true;
        DiagnosticResultMessage = $"Running {capability.Name}...";

        try
        {
            switch (capability.Id)
            {
                case "diag.usb_driver" when _driverService is not null:
                    var drv = await _driverService.InspectDriversAsync(includeAllUsb: false, cancellationToken).ConfigureAwait(false);
                    SetDiagnosticMessage(drv.Message);
                    break;
                case "diag.adb_props" when _adbService is not null:
                    var adb = await _adbService.EnumerateDevicesAsync(fetchProperties: true, cancellationToken).ConfigureAwait(false);
                    SetDiagnosticMessage(adb.Message);
                    break;
                case "diag.fastboot_vars" when _fastbootService is not null:
                    var fb = await _fastbootService.EnumerateDevicesAsync(fetchDetails: true, cancellationToken).ConfigureAwait(false);
                    SetDiagnosticMessage(fb.Message);
                    break;
                default:
                    SetDiagnosticMessage("Diagnostic service not available in this context.");
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            SetDiagnosticMessage("Diagnostic cancelled.");
        }
        catch (Exception ex)
        {
            SetDiagnosticMessage($"Diagnostic failed: {ex.Message}");
            _logger.LogError("Module", $"Diagnostic '{capability.Id}' failed.", ex);
        }
        finally
        {
            if (_dispatcher is not null)
            {
                _dispatcher.Invoke(() => IsRunningDiagnostic = false);
            }
            else
            {
                IsRunningDiagnostic = false;
            }
        }
    }

    private void SetDiagnosticMessage(string message)
    {
        if (_dispatcher is not null)
        {
            _dispatcher.Invoke(() => DiagnosticResultMessage = message);
        }
        else
        {
            DiagnosticResultMessage = message;
        }
    }

    private void LoadModuleForBrand(BrandProfile? brand)
    {
        if (brand is null)
        {
            return;
        }

        var module = _registry?.GetByBrandId(brand.Id);
        ActiveModule = module;

        Protocols.Clear();
        AvailableCapabilities.Clear();
        UnavailableCapabilities.Clear();

        if (module is not null)
        {
            SupportedFamiliesDisplay = string.Join(", ", module.SupportedDeviceFamilies);
            foreach (var p in module.SupportedProtocols)
            {
                Protocols.Add(p);
            }

            foreach (var c in module.Capabilities)
            {
                if (c.IsActionAvailable)
                {
                    AvailableCapabilities.Add(c);
                }
                else
                {
                    UnavailableCapabilities.Add(c);
                }
            }
        }
        else
        {
            SupportedFamiliesDisplay = brand.TargetPlatform;
        }

        UpdateDeviceContext(ConnectedDevice);
    }

    private void UpdateDeviceContext(UnifiedDeviceInfo? device)
    {
        DeviceIntelligence = _intelligenceService.Analyze(device);
        if (InspectedFirmware is not null)
        {
            ValidateCompatibility();
        }

        if (device is null)
        {
            DeviceMatchStatus = "No mobile device connected.";
            DeviceChipsetSummary = "Chipset: Unknown • COM Port: None";
            return;
        }

        DeviceChipsetSummary = $"Chipset: {device.ChipsetDisplay} • COM Port: {device.ComPortDisplay}";

        if (ActiveModule is not null && ActiveModule.MatchesDevice(device))
        {
            DeviceMatchStatus = $"Matched connected {device.DisplayName} ({device.ConnectionModeDisplay}) to {ActiveModule.DisplayName} module.";
            return;
        }

        var resolved = _registry?.ResolveForDevice(device);
        DeviceMatchStatus = resolved is not null
            ? $"Connected device '{device.DisplayName}' belongs to {resolved.DisplayName} (currently viewing {SelectedBrand.DisplayName})."
            : $"Connected device: {device.DisplayName} ({device.ConnectionModeDisplay}).";
    }
}
