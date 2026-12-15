using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Deterministic, read-only Phase 3.3 diagnostic rule engine.
/// Evaluates USB, ADB, Fastboot, Driver, COM, Chipset, Metadata, and OEM state with single-flight protection.
/// </summary>
public sealed class DiagnosticRuleEngine : IDiagnosticRuleEngine, IDisposable
{
    private readonly IDeviceIntelligenceService _intelligenceService;
    private readonly IManufacturerModuleRegistry _moduleRegistry;
    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private bool _disposed;

    public DiagnosticRuleEngine(
        IDeviceIntelligenceService intelligenceService,
        IManufacturerModuleRegistry moduleRegistry,
        IAppLogger logger)
    {
        _intelligenceService = intelligenceService ?? throw new ArgumentNullException(nameof(intelligenceService));
        _moduleRegistry = moduleRegistry ?? throw new ArgumentNullException(nameof(moduleRegistry));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public bool IsScanning { get; private set; }

    public async Task<DiagnosticSessionSummary> EvaluateAsync(
        UnifiedDeviceInfo? device,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();

        if (!await _scanLock.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("A diagnostic scan is already in progress.");
        }

        IsScanning = true;
        try
        {
            var now = DateTimeOffset.UtcNow;
            var intelligence = await _intelligenceService.AnalyzeAsync(device, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();

            var findings = new List<DiagnosticRuleResult>();
            var deviceId = device?.StableId ?? "Workstation";

            if (device is null || device.ConnectionMode == UnifiedConnectionMode.Disconnected)
            {
                findings.Add(new DiagnosticRuleResult
                {
                    CheckId = "USB-000",
                    Category = "USB",
                    Severity = DiagnosticRuleSeverity.Information,
                    Description = "No mobile device is currently connected or selected.",
                    Evidence = "UnifiedDeviceMonitor: 0 active mobile endpoints.",
                    RecommendedAction = "Connect an Android or Apple device using a data-capable USB cable and refresh.",
                    Timestamp = now,
                    DeviceId = deviceId
                });

                return BuildSessionSummary(device, intelligence, OverallDeviceHealth.Disconnected, findings, now);
            }

            EvaluateUsbRule(device, findings, now, deviceId);
            EvaluateAdbRule(device, findings, now, deviceId);
            EvaluateFastbootRule(device, findings, now, deviceId);
            EvaluateDriverRule(device, findings, now, deviceId);
            EvaluateComPortRule(device, findings, now, deviceId);
            EvaluateChipsetRule(device, intelligence, findings, now, deviceId);
            EvaluateMetadataRule(intelligence, findings, now, deviceId);
            EvaluateOemRule(device, intelligence, findings, now, deviceId);

            cancellationToken.ThrowIfCancellationRequested();

            var overallHealth = ClassifyOverallHealth(findings);
            var summary = BuildSessionSummary(device, intelligence, overallHealth, findings, now);

            _logger.LogInfo("Diagnostics", $"Completed diagnostic scan for '{summary.DeviceDisplayName}': Health={overallHealth}, Findings={findings.Count}.");
            return summary;
        }
        finally
        {
            IsScanning = false;
            if (!_disposed)
            {
                _scanLock.Release();
            }
        }
    }

    private static void EvaluateUsbRule(
        UnifiedDeviceInfo device,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (device.UsbInfo is null)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "USB-001",
                Category = "USB",
                Severity = DiagnosticRuleSeverity.Warning,
                Description = "Protocol endpoint detected without correlated Windows USB PnP record.",
                Evidence = $"Mode={device.ConnectionModeDisplay}; UsbInfo=Unavailable.",
                RecommendedAction = "Reconnect the USB cable or click Refresh USB to re-correlate Windows PnP.",
                Timestamp = now,
                DeviceId = deviceId
            });
            return;
        }

        if (device.ConnectionStatus != DeviceStatus.Connected)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "USB-002",
                Category = "USB",
                Severity = DiagnosticRuleSeverity.Critical,
                Description = $"USB device reported unstable or error status ({device.ConnectionStatus}).",
                Evidence = $"Detected via Windows PnP ({device.UsbInfo.DeviceId}).",
                RecommendedAction = "Inspect USB cable/port stability and check Windows Device Manager.",
                Timestamp = now,
                DeviceId = deviceId
            });
            return;
        }

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = "USB-001",
            Category = "USB",
            Severity = DiagnosticRuleSeverity.Information,
            Description = $"USB endpoint active in {device.ConnectionModeDisplay} mode.",
            Evidence = $"Detected via Windows PnP ({device.UsbInfo.VidPidDisplay}).",
            RecommendedAction = "No action required.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static void EvaluateAdbRule(
        UnifiedDeviceInfo device,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (device.AdbInfo is null)
        {
            var isApple = device.UsbInfo?.MobileCategory == MobileDeviceCategory.AppleMobile;
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "ADB-001",
                Category = "ADB",
                Severity = DiagnosticRuleSeverity.Information,
                Description = isApple ? "ADB is not applicable to Apple iOS devices." : "ADB transport is not currently active.",
                Evidence = isApple ? "Inferred from Apple USB VID_05AC." : "ADB enumeration returned no matching active serial.",
                RecommendedAction = isApple
                    ? "Use Apple-compatible USB/driver diagnostics only."
                    : "Enable USB Debugging in Developer Options if ADB telemetry is needed.",
                Timestamp = now,
                DeviceId = deviceId
            });
            return;
        }

        switch (device.AdbInfo.State)
        {
            case AdbDeviceState.Device:
                findings.Add(new DiagnosticRuleResult
                {
                    CheckId = "ADB-001",
                    Category = "ADB",
                    Severity = DiagnosticRuleSeverity.Information,
                    Description = $"ADB authorized and responsive (Android {device.AdbInfo.AndroidVersion}, SDK {device.AdbInfo.SdkVersion}).",
                    Evidence = $"Detected via ADB (`adb devices -l`, serial {device.AdbInfo.Serial}).",
                    RecommendedAction = "No action required.",
                    Timestamp = now,
                    DeviceId = deviceId
                });
                break;
            case AdbDeviceState.Unauthorized:
                findings.Add(new DiagnosticRuleResult
                {
                    CheckId = "ADB-002",
                    Category = "ADB",
                    Severity = DiagnosticRuleSeverity.Warning,
                    Description = "ADB device is unauthorized; property queries are blocked.",
                    Evidence = $"Detected via ADB (`unauthorized`, serial {device.AdbInfo.Serial}).",
                    RecommendedAction = "Unlock the device screen and accept the 'Allow USB debugging' RSA prompt.",
                    Timestamp = now,
                    DeviceId = deviceId
                });
                break;
            case AdbDeviceState.Offline:
                findings.Add(new DiagnosticRuleResult
                {
                    CheckId = "ADB-003",
                    Category = "ADB",
                    Severity = DiagnosticRuleSeverity.Error,
                    Description = "ADB device is offline and cannot respond to read-only queries.",
                    Evidence = $"Detected via ADB (`offline`, serial {device.AdbInfo.Serial}).",
                    RecommendedAction = "Reconnect the USB cable or restart the ADB server in the ADB tab.",
                    Timestamp = now,
                    DeviceId = deviceId
                });
                break;
            default:
                findings.Add(new DiagnosticRuleResult
                {
                    CheckId = "ADB-004",
                    Category = "ADB",
                    Severity = DiagnosticRuleSeverity.Information,
                    Description = $"ADB device reported state '{device.AdbInfo.State}'.",
                    Evidence = $"Detected via ADB (serial {device.AdbInfo.Serial}).",
                    RecommendedAction = "Verify device mode before running ADB diagnostics.",
                    Timestamp = now,
                    DeviceId = deviceId
                });
                break;
        }
    }

    private static void EvaluateFastbootRule(
        UnifiedDeviceInfo device,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (device.FastbootInfo is null)
        {
            return;
        }

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = "FB-001",
            Category = "Fastboot",
            Severity = DiagnosticRuleSeverity.Information,
            Description = $"Fastboot bootloader active (Product: {device.FastbootInfo.Product}, Unlocked: {device.FastbootInfo.UnlockedState}).",
            Evidence = $"Detected via Fastboot (`fastboot devices` / `getvar`, serial {device.FastbootInfo.Serial}).",
            RecommendedAction = "Read-only bootloader telemetry available.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static void EvaluateDriverRule(
        UnifiedDeviceInfo device,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (device.DriverInfo is null)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "DRV-000",
                Category = "Driver",
                Severity = DiagnosticRuleSeverity.Information,
                Description = "No Windows PnP driver record was correlated with this endpoint.",
                Evidence = "DriverInspectionService returned no matching DeviceID.",
                RecommendedAction = "Open the Drivers tab and run Scan Drivers to inspect PnP driver health.",
                Timestamp = now,
                DeviceId = deviceId
            });
            return;
        }

        var health = device.DriverInfo.Status.Health;
        var severity = health switch
        {
            DriverHealthStatus.Healthy => DiagnosticRuleSeverity.Information,
            DriverHealthStatus.MissingDriver => DiagnosticRuleSeverity.Critical,
            DriverHealthStatus.DriverError => DiagnosticRuleSeverity.Critical,
            DriverHealthStatus.Disabled => DiagnosticRuleSeverity.Error,
            _ => DiagnosticRuleSeverity.Warning
        };

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = health == DriverHealthStatus.Healthy ? "DRV-001" : "DRV-002",
            Category = "Driver",
            Severity = severity,
            Description = $"Windows driver status: {device.DriverInfo.Status.StatusText}.",
            Evidence = $"Detected via WMI PnP ({device.DriverInfo.DriverProvider}, v{device.DriverInfo.DriverVersion}).",
            RecommendedAction = health == DriverHealthStatus.Healthy
                ? "Driver is healthy; no action required."
                : device.DriverInfo.Guidance?.InstallSteps ?? "Install official OEM USB drivers and re-scan.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static void EvaluateComPortRule(
        UnifiedDeviceInfo device,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (device.SerialPortInfo is null)
        {
            return;
        }

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = "COM-001",
            Category = "COM Port",
            Severity = DiagnosticRuleSeverity.Information,
            Description = $"Correlated read-only serial port {device.SerialPortInfo.PortName} ({device.SerialPortInfo.Category}).",
            Evidence = $"Detected via WMI PnP ({device.SerialPortInfo.Description}).",
            RecommendedAction = "Port monitored read-only; no low-level bootloader communication performed.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static void EvaluateChipsetRule(
        UnifiedDeviceInfo device,
        DeviceIntelligenceResult intelligence,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (intelligence.Hardware.ChipsetPlatform.Origin == PropertyOrigin.Unavailable &&
            intelligence.Hardware.ChipsetVendor.Origin == PropertyOrigin.Unavailable)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "CHIP-002",
                Category = "Chipset",
                Severity = DiagnosticRuleSeverity.Information,
                Description = "Chipset platform and vendor could not be determined in the current mode.",
                Evidence = "Unavailable across USB PnP, ADB, and Fastboot.",
                RecommendedAction = "Connect in authorized ADB or Bootloader/EDL/BROM mode to inspect chipset telemetry.",
                Timestamp = now,
                DeviceId = deviceId
            });
            return;
        }

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = "CHIP-001",
            Category = "Chipset",
            Severity = DiagnosticRuleSeverity.Information,
            Description = $"Chipset identified: {device.ChipsetDisplay}.",
            Evidence = $"Vendor [{intelligence.Hardware.ChipsetVendor.Origin}], Platform [{intelligence.Hardware.ChipsetPlatform.Origin}] ({device.ChipsetInfo.Source}).",
            RecommendedAction = "No action required.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static void EvaluateMetadataRule(
        DeviceIntelligenceResult intelligence,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        if (intelligence.Conflicts.Count > 0)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "META-001",
                Category = "Metadata",
                Severity = DiagnosticRuleSeverity.Warning,
                Description = string.Join(" ", intelligence.Conflicts),
                Evidence = $"Cross-source check between USB PnP and protocol telemetry (Confidence: {intelligence.ConfidenceDisplay}).",
                RecommendedAction = "Ensure only one target device is connected and re-scan USB/ADB.",
                Timestamp = now,
                DeviceId = deviceId
            });
        }
        else if (intelligence.MissingFields.Count > 0)
        {
            findings.Add(new DiagnosticRuleResult
            {
                CheckId = "META-002",
                Category = "Metadata",
                Severity = DiagnosticRuleSeverity.Information,
                Description = $"Some hardware fields are unavailable: {string.Join(", ", intelligence.MissingFields)}.",
                Evidence = $"Identification confidence: {intelligence.ConfidenceDisplay}.",
                RecommendedAction = "Enable authorized ADB or Fastboot diagnostics if fuller metadata is needed.",
                Timestamp = now,
                DeviceId = deviceId
            });
        }
    }

    private void EvaluateOemRule(
        UnifiedDeviceInfo device,
        DeviceIntelligenceResult intelligence,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now,
        string deviceId)
    {
        var module = _moduleRegistry.ResolveForDevice(device);
        var availableCount = module.GetAvailableCapabilitiesForDevice(device).Count;

        findings.Add(new DiagnosticRuleResult
        {
            CheckId = "OEM-001",
            Category = "OEM",
            Severity = DiagnosticRuleSeverity.Information,
            Description = $"Matched OEM module '{module.DisplayName}' ({availableCount} read-only diagnostic capabilities available in current mode).",
            Evidence = $"Resolved via ManufacturerModuleRegistry (Confidence: {intelligence.ConfidenceDisplay}).",
            RecommendedAction = availableCount > 0
                ? $"Use the {module.DisplayName} workspace for OEM-specific read-only diagnostics."
                : $"Switch the device to a supported diagnostic mode for {module.DisplayName} checks.",
            Timestamp = now,
            DeviceId = deviceId
        });
    }

    private static OverallDeviceHealth ClassifyOverallHealth(IReadOnlyList<DiagnosticRuleResult> findings)
    {
        if (findings.Any(f => f.Severity == DiagnosticRuleSeverity.Critical))
        {
            return OverallDeviceHealth.Critical;
        }

        if (findings.Any(f => f.Severity is DiagnosticRuleSeverity.Error or DiagnosticRuleSeverity.Warning))
        {
            return OverallDeviceHealth.Warning;
        }

        return OverallDeviceHealth.Healthy;
    }

    private static DiagnosticSessionSummary BuildSessionSummary(
        UnifiedDeviceInfo? device,
        DeviceIntelligenceResult intelligence,
        OverallDeviceHealth overallHealth,
        List<DiagnosticRuleResult> findings,
        DateTimeOffset now)
    {
        var infoCount = findings.Count(f => f.Severity == DiagnosticRuleSeverity.Information);
        var warnCount = findings.Count(f => f.Severity == DiagnosticRuleSeverity.Warning);
        var errCount = findings.Count(f => f.Severity == DiagnosticRuleSeverity.Error);
        var critCount = findings.Count(f => f.Severity == DiagnosticRuleSeverity.Critical);

        var recommendations = findings
            .Where(f => !string.IsNullOrWhiteSpace(f.RecommendedAction) &&
                        !f.RecommendedAction.Equals("No action required.", StringComparison.OrdinalIgnoreCase))
            .Select(f => f.RecommendedAction)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new DiagnosticSessionSummary
        {
            DeviceStableId = device?.StableId ?? "Workstation",
            DeviceDisplayName = device?.DisplayName ?? "No Device Connected",
            Manufacturer = device?.Manufacturer ?? "Unknown",
            ConnectionMode = device?.ConnectionModeDisplay ?? "Disconnected",
            OverallHealth = overallHealth,
            Confidence = intelligence.Confidence,
            Timestamp = now,
            InfoCount = infoCount,
            WarningCount = warnCount,
            ErrorCount = errCount,
            CriticalCount = critCount,
            SummaryText = $"{overallHealth} • {findings.Count} check(s): {critCount} critical, {errCount} error, {warnCount} warning, {infoCount} info.",
            Findings = findings,
            Recommendations = recommendations
        };
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _scanLock.Dispose();
    }
}
