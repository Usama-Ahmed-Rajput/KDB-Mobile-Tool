using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Read-only device intelligence and diagnostic engine.
/// Evaluates confidence, provenance, conflicts, missing fields, and actionable recommendations.
/// </summary>
public sealed class DeviceIntelligenceService : IDeviceIntelligenceService
{
    private static readonly IReadOnlyDictionary<string, string> VidToManufacturer =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["04E8"] = "Samsung",
            ["2717"] = "Xiaomi",
            ["12D1"] = "Huawei",
            ["22D9"] = "OPPO",
            ["2D95"] = "Vivo",
            ["1004"] = "LG",
            ["0421"] = "Nokia",
            ["17EF"] = "Lenovo",
            ["22B8"] = "Motorola",
            ["05AC"] = "Apple",
            ["18D1"] = "Google"
        };

    private readonly IManufacturerModuleRegistry? _moduleRegistry;
    private readonly IAppLogger? _logger;

    public DeviceIntelligenceService(
        IManufacturerModuleRegistry? moduleRegistry = null,
        IAppLogger? logger = null)
    {
        _moduleRegistry = moduleRegistry;
        _logger = logger;
    }

    public Task<DeviceIntelligenceResult> AnalyzeAsync(
        UnifiedDeviceInfo? device,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = Analyze(device);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(result);
    }

    public DeviceIntelligenceResult Analyze(UnifiedDeviceInfo? device)
    {
        if (device is null || device.ConnectionMode == UnifiedConnectionMode.Disconnected)
        {
            return new DeviceIntelligenceResult
            {
                Confidence = IdentificationConfidence.Unknown,
                ConfidenceReason = "No mobile device connected.",
                ResolvedBrandName = "None",
                Hardware = new HardwareIntelligenceProfile
                {
                    UsbConnectionMode = "Disconnected",
                    DriverHealth = "Not Scanned",
                    DiagnosticAvailability = "Connect a mobile device via USB to run diagnostics."
                },
                DiagnosticChecks =
                [
                    new DiagnosticCheckItem(
                        "USB Connection",
                        DiagnosticSeverity.Info,
                        "No mobile device detected.",
                        "Connect a mobile device with a data-capable USB cable.")
                ],
                MissingFields = ["Manufacturer", "Model", "Chipset", "ADB", "Fastboot"],
                Recommendations = ["Connect an Android or Apple device using a USB data cable."]
            };
        }

        var hardware = BuildHardwareProfile(device);
        var conflicts = DetectConflicts(device);
        var missing = CollectMissingFields(hardware);
        var checks = BuildDiagnosticChecks(device, hardware, conflicts);
        var (confidence, reason) = EvaluateConfidence(device, hardware, conflicts);

        var resolvedBrand = _moduleRegistry?.ResolveForDevice(device).DisplayName
            ?? (hardware.Manufacturer.Origin != PropertyOrigin.Unavailable ? hardware.Manufacturer.Value : "Universal");

        var recommendations = checks
            .Where(c => !string.IsNullOrWhiteSpace(c.Recommendation))
            .Select(c => c.Recommendation!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        _logger?.LogDebug("Intelligence", $"Analyzed '{device.DisplayName}': Confidence={confidence}, Conflicts={conflicts.Count}, Missing={missing.Count}.");

        return new DeviceIntelligenceResult
        {
            Confidence = confidence,
            ConfidenceReason = reason,
            ResolvedBrandName = resolvedBrand,
            Hardware = hardware,
            DiagnosticChecks = checks,
            MissingFields = missing,
            Conflicts = conflicts,
            Recommendations = recommendations
        };
    }

    private static HardwareIntelligenceProfile BuildHardwareProfile(UnifiedDeviceInfo device)
    {
        var manufacturer = ResolveManufacturer(device);
        var model = ResolveModel(device);

        var chipsetVendor = device.ChipsetInfo.Vendor != "Unknown"
            ? new HardwareFieldValue(
                device.ChipsetInfo.Vendor,
                device.ChipsetInfo.Source.Contains("Windows PnP", StringComparison.OrdinalIgnoreCase) &&
                device.ConnectionMode is UnifiedConnectionMode.QualcommEdl or UnifiedConnectionMode.MediaTekBrom
                    ? PropertyOrigin.Detected
                    : PropertyOrigin.Inferred,
                device.ChipsetInfo.Source)
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var platform = device.ChipsetInfo.Platform != "Unknown"
            ? new HardwareFieldValue(device.ChipsetInfo.Platform, PropertyOrigin.Detected, "ADB (ro.board.platform)")
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var board = device.ChipsetInfo.Board != "Unknown"
            ? new HardwareFieldValue(
                device.ChipsetInfo.Board,
                PropertyOrigin.Detected,
                device.AdbInfo is not null ? "ADB (ro.hardware)" : "Fastboot (getvar product)")
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var hwId = !string.IsNullOrWhiteSpace(device.UsbInfo?.HardwareId) && device.UsbInfo.HardwareId != "Unknown"
            ? new HardwareFieldValue(device.UsbInfo.HardwareId, PropertyOrigin.Detected, "Windows PnP")
            : !string.IsNullOrWhiteSpace(device.AdbInfo?.BootHardware) && device.AdbInfo.BootHardware != "Unknown"
                ? new HardwareFieldValue(device.AdbInfo.BootHardware, PropertyOrigin.Detected, "ADB (ro.boot.hardware)")
                : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var androidVer = device.AdbInfo is { IsAuthorized: true } && device.AdbInfo.AndroidVersion != "Unknown"
            ? new HardwareFieldValue(device.AdbInfo.AndroidVersion, PropertyOrigin.Detected, "ADB")
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var sdkVer = device.AdbInfo is { IsAuthorized: true } && device.AdbInfo.SdkVersion != "Unknown"
            ? new HardwareFieldValue(device.AdbInfo.SdkVersion, PropertyOrigin.Detected, "ADB")
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var bootloader = device.FastbootInfo is not null && device.FastbootInfo.UnlockedState != "Unknown"
            ? new HardwareFieldValue(device.FastbootInfo.UnlockedState, PropertyOrigin.Detected, "Fastboot (getvar unlocked)")
            : new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");

        var availableSources = new List<string>();
        if (device.UsbInfo is not null) availableSources.Add("USB PnP");
        if (device.AdbInfo is { IsAuthorized: true }) availableSources.Add("ADB");
        else if (device.AdbInfo is not null) availableSources.Add($"ADB ({device.AdbStatusDisplay})");
        if (device.FastbootInfo is not null) availableSources.Add("Fastboot");
        if (device.DriverInfo is not null) availableSources.Add("Driver");
        if (device.SerialPortInfo is not null) availableSources.Add($"COM ({device.SerialPortInfo.PortName})");

        return new HardwareIntelligenceProfile
        {
            Manufacturer = manufacturer,
            Model = model,
            ChipsetVendor = chipsetVendor,
            ChipsetPlatform = platform,
            Board = board,
            HardwareIdentifier = hwId,
            AndroidVersion = androidVer,
            SdkVersion = sdkVer,
            BootloaderState = bootloader,
            UsbConnectionMode = device.ConnectionModeDisplay,
            DriverHealth = device.DriverHealthDisplay,
            DiagnosticAvailability = availableSources.Count > 0 ? string.Join(" + ", availableSources) : "Limited"
        };
    }

    private static HardwareFieldValue ResolveManufacturer(UnifiedDeviceInfo device)
    {
        if (device.AdbInfo is { IsAuthorized: true } && device.AdbInfo.Manufacturer != "Unknown")
        {
            return new HardwareFieldValue(device.AdbInfo.Manufacturer, PropertyOrigin.Detected, "ADB");
        }

        if (device.UsbInfo is not null && !string.IsNullOrWhiteSpace(device.UsbInfo.VendorId) &&
            VidToManufacturer.TryGetValue(device.UsbInfo.VendorId, out var vidBrand))
        {
            return new HardwareFieldValue(vidBrand, PropertyOrigin.Inferred, $"USB VID_{device.UsbInfo.VendorId}");
        }

        if (device.UsbInfo is not null && device.UsbInfo.Manufacturer != "Unknown")
        {
            return new HardwareFieldValue(device.UsbInfo.Manufacturer, PropertyOrigin.Detected, "Windows PnP");
        }

        return new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");
    }

    private static HardwareFieldValue ResolveModel(UnifiedDeviceInfo device)
    {
        if (device.AdbInfo is { IsAuthorized: true } && device.AdbInfo.Model != "Unknown")
        {
            return new HardwareFieldValue(device.AdbInfo.Model, PropertyOrigin.Detected, "ADB");
        }

        if (device.FastbootInfo is not null && device.FastbootInfo.Product != "Unknown")
        {
            return new HardwareFieldValue(device.FastbootInfo.Product, PropertyOrigin.Detected, "Fastboot");
        }

        if (device.UsbInfo is not null && device.UsbInfo.Name != "Unknown")
        {
            return new HardwareFieldValue(device.UsbInfo.Name, PropertyOrigin.Inferred, "Windows PnP Device Name");
        }

        return new HardwareFieldValue("Unknown", PropertyOrigin.Unavailable, "None");
    }

    private static List<string> DetectConflicts(UnifiedDeviceInfo device)
    {
        var conflicts = new List<string>();

        if (device.AdbInfo is { IsAuthorized: true } &&
            device.UsbInfo is not null &&
            !string.IsNullOrWhiteSpace(device.UsbInfo.VendorId) &&
            VidToManufacturer.TryGetValue(device.UsbInfo.VendorId, out var vidBrand) &&
            device.AdbInfo.Manufacturer != "Unknown" &&
            !device.AdbInfo.Manufacturer.Contains(vidBrand, StringComparison.OrdinalIgnoreCase) &&
            !vidBrand.Contains(device.AdbInfo.Manufacturer, StringComparison.OrdinalIgnoreCase))
        {
            // Google VID 18D1 is commonly shared across Android OEMs in ADB/Fastboot; only flag non-Google OEM mismatches.
            if (!string.Equals(device.UsbInfo.VendorId, "18D1", StringComparison.OrdinalIgnoreCase))
            {
                conflicts.Add($"Manufacturer conflict: USB VID_{device.UsbInfo.VendorId} indicates '{vidBrand}' while ADB reports '{device.AdbInfo.Manufacturer}'.");
            }
        }

        if (device.AdbInfo is not null &&
            device.FastbootInfo is not null &&
            !device.AdbInfo.Serial.Equals(device.FastbootInfo.Serial, StringComparison.OrdinalIgnoreCase))
        {
            conflicts.Add($"Serial mismatch: ADB reports '{device.AdbInfo.Serial}' while Fastboot reports '{device.FastbootInfo.Serial}'.");
        }

        return conflicts;
    }

    private static List<string> CollectMissingFields(HardwareIntelligenceProfile hw)
    {
        var missing = new List<string>();
        if (hw.Manufacturer.Origin == PropertyOrigin.Unavailable) missing.Add("Manufacturer");
        if (hw.Model.Origin == PropertyOrigin.Unavailable) missing.Add("Model");
        if (hw.ChipsetPlatform.Origin == PropertyOrigin.Unavailable) missing.Add("Chipset Platform");
        if (hw.Board.Origin == PropertyOrigin.Unavailable) missing.Add("Board");
        if (hw.AndroidVersion.Origin == PropertyOrigin.Unavailable) missing.Add("Android Version");
        if (hw.BootloaderState.Origin == PropertyOrigin.Unavailable) missing.Add("Bootloader State");
        return missing;
    }

    private static List<DiagnosticCheckItem> BuildDiagnosticChecks(
        UnifiedDeviceInfo device,
        HardwareIntelligenceProfile hw,
        List<string> conflicts)
    {
        var checks = new List<DiagnosticCheckItem>();

        // 1. USB Health
        if (device.UsbInfo is not null)
        {
            var isOk = device.ConnectionStatus == DeviceStatus.Connected;
            checks.Add(new DiagnosticCheckItem(
                "USB Connection",
                isOk ? DiagnosticSeverity.Pass : DiagnosticSeverity.Warning,
                isOk ? $"USB active ({device.ConnectionModeDisplay})." : $"USB status: {device.ConnectionStatus}.",
                isOk ? null : "Reconnect USB data cable and check Windows Device Manager."));
        }
        else
        {
            checks.Add(new DiagnosticCheckItem(
                "USB Connection",
                DiagnosticSeverity.Warning,
                "Protocol device detected without correlated Windows USB PnP record.",
                "Click Refresh USB to re-correlate PnP endpoints."));
        }

        // 2. ADB Availability & Authorization
        if (device.AdbInfo is null)
        {
            var isApple = device.UsbInfo?.MobileCategory == MobileDeviceCategory.AppleMobile;
            checks.Add(new DiagnosticCheckItem(
                "ADB Diagnostics",
                DiagnosticSeverity.Info,
                isApple ? "Not applicable to Apple iOS devices." : "ADB interface not active.",
                isApple ? null : "Enable USB Debugging on the Android device if ADB diagnostics are needed."));
        }
        else if (device.AdbInfo.State == AdbDeviceState.Unauthorized)
        {
            checks.Add(new DiagnosticCheckItem(
                "ADB Authorization",
                DiagnosticSeverity.Warning,
                "ADB device is unauthorized.",
                "Unlock the phone and accept the 'Allow USB debugging' RSA prompt."));
        }
        else if (device.AdbInfo.State == AdbDeviceState.Offline)
        {
            checks.Add(new DiagnosticCheckItem(
                "ADB Connection",
                DiagnosticSeverity.Error,
                "ADB device is offline.",
                "Reconnect the USB cable or restart the ADB server from the ADB tab."));
        }
        else
        {
            checks.Add(new DiagnosticCheckItem(
                "ADB Diagnostics",
                DiagnosticSeverity.Pass,
                $"Authorized ADB ({device.AdbInfo.Serial})."));
        }

        // 3. Fastboot Availability
        if (device.FastbootInfo is not null)
        {
            checks.Add(new DiagnosticCheckItem(
                "Fastboot Mode",
                DiagnosticSeverity.Pass,
                $"Bootloader detected (Unlocked: {device.FastbootInfo.UnlockedState})."));
        }
        else
        {
            checks.Add(new DiagnosticCheckItem(
                "Fastboot Mode",
                DiagnosticSeverity.Info,
                "Device is not in Fastboot/Bootloader mode."));
        }

        // 4. Driver Health
        if (device.DriverInfo is null)
        {
            checks.Add(new DiagnosticCheckItem(
                "Driver Health",
                DiagnosticSeverity.Info,
                "Driver scan not correlated for this endpoint.",
                "Open the Drivers tab and run Scan Drivers to verify driver signatures."));
        }
        else if (device.DriverInfo.Status.Health == DriverHealthStatus.Healthy)
        {
            checks.Add(new DiagnosticCheckItem(
                "Driver Health",
                DiagnosticSeverity.Pass,
                $"Healthy ({device.DriverInfo.DriverProvider} {device.DriverInfo.DriverVersion})."));
        }
        else
        {
            checks.Add(new DiagnosticCheckItem(
                "Driver Health",
                DiagnosticSeverity.Error,
                device.DriverInfo.Status.StatusText,
                device.DriverInfo.Guidance?.InstallSteps ?? "Install official OEM USB drivers and re-scan."));
        }

        // 5. Chipset Identification
        if (hw.ChipsetPlatform.Origin == PropertyOrigin.Detected || hw.ChipsetVendor.Origin != PropertyOrigin.Unavailable)
        {
            checks.Add(new DiagnosticCheckItem(
                "Chipset Identification",
                DiagnosticSeverity.Pass,
                $"Chipset: {device.ChipsetDisplay}."));
        }
        else
        {
            checks.Add(new DiagnosticCheckItem(
                "Chipset Identification",
                DiagnosticSeverity.Info,
                "Chipset platform could not be determined in current connection mode.",
                "Connect via authorized ADB or Bootloader/EDL/BROM mode for chipset telemetry."));
        }

        // 6. Conflicts
        if (conflicts.Count > 0)
        {
            checks.Add(new DiagnosticCheckItem(
                "Metadata Consistency",
                DiagnosticSeverity.Warning,
                string.Join(" ", conflicts),
                "Verify only one mobile device is attached and re-scan USB/ADB."));
        }

        return checks;
    }

    private static (IdentificationConfidence Confidence, string Reason) EvaluateConfidence(
        UnifiedDeviceInfo device,
        HardwareIntelligenceProfile hw,
        List<string> conflicts)
    {
        if (conflicts.Count > 0)
        {
            return (IdentificationConfidence.Partial, "Conflicting metadata detected between USB PnP and protocol sources.");
        }

        var hasUsb = device.UsbInfo is not null;
        var hasAuthorizedAdb = device.AdbInfo is { IsAuthorized: true };
        var hasFastboot = device.FastbootInfo is not null;

        if ((hasAuthorizedAdb || hasFastboot) && hasUsb &&
            hw.Manufacturer.Origin != PropertyOrigin.Unavailable &&
            hw.Model.Origin != PropertyOrigin.Unavailable)
        {
            return (IdentificationConfidence.Confirmed, "Corroborated by Windows USB PnP and active protocol telemetry.");
        }

        if (hasAuthorizedAdb || hasFastboot ||
            (hasUsb && device.SerialPortInfo is not null &&
             device.ConnectionMode is UnifiedConnectionMode.QualcommEdl or UnifiedConnectionMode.MediaTekBrom or UnifiedConnectionMode.SamsungDownloadMode))
        {
            return (IdentificationConfidence.HighConfidence, "Verified via active protocol or OEM boot-mode COM/USB signature.");
        }

        if (hasUsb || device.AdbInfo is not null)
        {
            return (IdentificationConfidence.Partial,
                device.AdbInfo is { IsAuthorized: false }
                    ? "ADB authorization pending; full device properties unavailable."
                    : "Detected via USB PnP only; protocol properties unavailable.");
        }

        return (IdentificationConfidence.Unknown, "Insufficient device metadata available.");
    }
}
