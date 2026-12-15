using System.Text;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Pure analyzer that correlates raw Windows PnP entities and signed driver records,
/// identifies verified mobile OEMs, maps PnP error codes, and builds technician guidance.
/// </summary>
public sealed class DriverInspectionAnalyzer
{
    private readonly IMobileDeviceClassifier _classifier;

    private static readonly Dictionary<string, string> VerifiedVidToOem = new(StringComparer.OrdinalIgnoreCase)
    {
        ["04E8"] = "Samsung",
        ["2717"] = "Xiaomi",
        ["12D1"] = "Huawei",
        ["22D9"] = "OPPO",
        ["2D95"] = "Vivo",
        ["22B8"] = "Motorola",
        ["0421"] = "Nokia",
        ["2E04"] = "Nokia",
        ["17EF"] = "Lenovo",
        ["05AC"] = "Apple",
        ["18D1"] = "Google",
        ["0E8D"] = "MediaTek (Tecno / Infinix)",
        ["05C6"] = "Universal Android (Qualcomm)",
        ["2A70"] = "Universal Android",
        ["0FCE"] = "Universal Android",
        ["0BB4"] = "Universal Android",
        ["19D2"] = "Universal Android",
        ["2A45"] = "Universal Android",
        ["2B0E"] = "Universal Android"
    };

    public DriverInspectionAnalyzer(IMobileDeviceClassifier classifier)
    {
        _classifier = classifier ?? throw new ArgumentNullException(nameof(classifier));
    }

    public IReadOnlyList<DriverInfo> Analyze(
        IReadOnlyList<RawPnpDeviceRecord> pnpDevices,
        IReadOnlyList<RawSignedDriverRecord> signedDrivers,
        bool includeAllUsb)
    {
        var signedLookup = new Dictionary<string, RawSignedDriverRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var sd in signedDrivers)
        {
            if (!string.IsNullOrWhiteSpace(sd.DeviceId) && !signedLookup.ContainsKey(sd.DeviceId))
            {
                signedLookup[sd.DeviceId] = sd;
            }
        }

        var results = new List<DriverInfo>();
        foreach (var pnp in pnpDevices)
        {
            if (string.IsNullOrWhiteSpace(pnp.DeviceId))
            {
                continue;
            }

            var (vid, pid) = UsbIdParser.ExtractVidPid(pnp.DeviceId);
            if (vid is null && pid is null)
            {
                (vid, pid) = UsbIdParser.ExtractVidPid(pnp.HardwareId);
            }

            var usbModel = new UsbDeviceInfo
            {
                DeviceId = pnp.DeviceId,
                Name = UsbIdParser.NormalizeOrUnknown(pnp.Name ?? pnp.Description),
                Description = UsbIdParser.NormalizeOrUnknown(pnp.Description),
                Manufacturer = UsbIdParser.NormalizeOrUnknown(pnp.Manufacturer),
                HardwareId = UsbIdParser.NormalizeOrUnknown(pnp.HardwareId),
                CompatibleIds = pnp.CompatibleIds,
                PnpClass = UsbIdParser.NormalizeOrUnknown(pnp.PnpClass),
                Service = UsbIdParser.NormalizeOrUnknown(pnp.Service),
                VendorId = vid,
                ProductId = pid,
                Status = pnp.ConfigManagerErrorCode == 0 ? DeviceStatus.Connected : DeviceStatus.Error
            };

            var classification = _classifier.Classify(usbModel);
            var isKnownMobileVid = vid is not null && VerifiedVidToOem.ContainsKey(vid);

            // Include verified mobile devices OR devices with a known mobile VID that currently lack a driver (e.g. Code 28).
            if (!includeAllUsb && !classification.IsMobileServicingDevice && !isKnownMobileVid)
            {
                continue;
            }

            signedLookup.TryGetValue(pnp.DeviceId, out var signed);

            var oem = IdentifyOem(vid, usbModel);
            var role = MapInterfaceRole(classification.Category, isKnownMobileVid);
            var status = MapDriverStatus(pnp.ConfigManagerErrorCode, pnp.Status);
            var guidance = BuildGuidanceIfNeeded(status, oem, usbModel);

            results.Add(new DriverInfo
            {
                DeviceId = pnp.DeviceId,
                DeviceName = usbModel.Name,
                HardwareId = usbModel.HardwareId,
                CompatibleIds = pnp.CompatibleIds,
                Manufacturer = usbModel.Manufacturer,
                OemCategory = oem,
                InterfaceRole = role,
                DriverProvider = UsbIdParser.NormalizeOrUnknown(signed?.DriverProviderName),
                DriverVersion = UsbIdParser.NormalizeOrUnknown(signed?.DriverVersion),
                DriverDate = FormatWmiDriverDate(signed?.DriverDate),
                InfName = UsbIdParser.NormalizeOrUnknown(signed?.InfName),
                Signer = UsbIdParser.NormalizeOrUnknown(signed?.Signer),
                IsSigned = signed?.IsSigned ?? false,
                Status = status,
                Guidance = guidance
            });
        }

        return results
            .OrderBy(d => d.Status.Health == DriverHealthStatus.Healthy ? 1 : 0)
            .ThenBy(d => d.OemCategory, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.DeviceName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string IdentifyOem(string? vendorId, UsbDeviceInfo usb)
    {
        if (string.IsNullOrWhiteSpace(vendorId) || !VerifiedVidToOem.TryGetValue(vendorId, out var oem))
        {
            return usb.IsMobileServicingDevice ? "Universal Android" : "Unknown";
        }

        if (oem.StartsWith("MediaTek", StringComparison.OrdinalIgnoreCase))
        {
            var text = $"{usb.Name} {usb.Description}";
            if (text.Contains("Tecno", StringComparison.OrdinalIgnoreCase))
            {
                return "Tecno";
            }

            if (text.Contains("Infinix", StringComparison.OrdinalIgnoreCase))
            {
                return "Infinix";
            }
        }

        return oem;
    }

    public static DriverInterfaceRole MapInterfaceRole(MobileDeviceCategory category, bool isKnownMobileVid) =>
        category switch
        {
            MobileDeviceCategory.AdbInterface => DriverInterfaceRole.AdbInterface,
            MobileDeviceCategory.FastbootInterface => DriverInterfaceRole.FastbootInterface,
            MobileDeviceCategory.AndroidMtpPtp => DriverInterfaceRole.MtpInterface,
            MobileDeviceCategory.SamsungMobile or MobileDeviceCategory.XiaomiMobile or
            MobileDeviceCategory.AppleMobile or MobileDeviceCategory.QualcommEdl or
            MobileDeviceCategory.MediaTekPreloader or MobileDeviceCategory.AndroidComposite => DriverInterfaceRole.OemUsb,
            _ => isKnownMobileVid ? DriverInterfaceRole.UnknownMobileUsb : DriverInterfaceRole.GeneralUsb
        };

    public static DriverStatus MapDriverStatus(uint? errorCode, string? pnpStatus)
    {
        if (!errorCode.HasValue)
        {
            return string.Equals(pnpStatus, "OK", StringComparison.OrdinalIgnoreCase)
                ? new DriverStatus(DriverHealthStatus.Healthy, 0, "Healthy")
                : new DriverStatus(DriverHealthStatus.Unknown, null, "Unknown");
        }

        return errorCode.Value switch
        {
            0 => new DriverStatus(DriverHealthStatus.Healthy, 0, "Healthy", "Driver is installed and operating normally."),
            28 => new DriverStatus(DriverHealthStatus.MissingDriver, 28, "Missing Driver (Code 28)", "No compatible Windows driver is installed for this device."),
            22 => new DriverStatus(DriverHealthStatus.Disabled, 22, "Disabled (Code 22)", "Device is disabled in Windows Device Manager."),
            10 => new DriverStatus(DriverHealthStatus.DriverError, 10, "Cannot Start (Code 10)", "The device driver failed to start."),
            31 => new DriverStatus(DriverHealthStatus.DriverError, 31, "Not Working Properly (Code 31)", "Windows cannot load the required drivers for this device."),
            39 => new DriverStatus(DriverHealthStatus.DriverError, 39, "Driver Corrupted (Code 39)", "Windows cannot load the driver because it may be corrupted or missing."),
            _ => new DriverStatus(DriverHealthStatus.DriverError, errorCode.Value, $"Driver Error (Code {errorCode.Value})", $"Windows PnP reported error code {errorCode.Value}.")
        };
    }

    private static DriverGuidanceInfo? BuildGuidanceIfNeeded(DriverStatus status, string oem, UsbDeviceInfo usb)
    {
        if (status.Health == DriverHealthStatus.Healthy || status.Health == DriverHealthStatus.Unknown)
        {
            return null;
        }

        if (status.Health == DriverHealthStatus.Disabled)
        {
            return new DriverGuidanceInfo(
                OemName: oem,
                RecommendedSource: "Windows Device Manager",
                InstallSteps: $"1. Open Windows Device Manager.\n2. Locate '{usb.Name}' ({usb.VidPidDisplay}).\n3. Right-click and select 'Enable device'.",
                RescanInstruction: "Click 'Scan Drivers' after enabling the device.");
        }

        var source = oem switch
        {
            "Samsung" => "Official Samsung Android USB Driver (developer.samsung.com)",
            "Xiaomi" => "Official Xiaomi USB / Mi Flash Driver Package",
            "Huawei" => "Official Huawei HiSuite / Handset WinDriver",
            "OPPO" => "Official OPPO / Qualcomm USB Driver",
            "Vivo" => "Official Vivo USB Driver",
            "Motorola" => "Official Motorola Device Manager USB Driver",
            "Nokia" => "Official Google / HMD USB Driver",
            "Lenovo" => "Official Lenovo Mobile USB Driver",
            "Tecno" or "Infinix" or "MediaTek (Tecno / Infinix)" => "Official MediaTek / OEM VCOM & ADB USB Driver",
            "Apple" => "Official Apple Mobile Device Support (Apple Devices / iTunes)",
            "Google" => "Official Google USB Driver (Android SDK Manager)",
            _ => "Official Google USB Driver or OEM Support Portal"
        };

        return new DriverGuidanceInfo(
            OemName: oem,
            RecommendedSource: source,
            InstallSteps:
                $"1. Download the signed driver package from {source}.\n" +
                $"2. Install the package as Administrator (or update '{usb.Name}' via Device Manager -> Update Driver).\n" +
                $"3. Reconnect the USB data cable if prompted.",
            RescanInstruction: "Click 'Scan Drivers' to verify the driver health changes to Healthy.");
    }

    private static string FormatWmiDriverDate(string? rawDate)
    {
        if (string.IsNullOrWhiteSpace(rawDate))
        {
            return "Unknown";
        }

        // WMI CIM_DATETIME format: yyyyMMddHHmmss.ffffff+UUU
        if (rawDate.Length >= 8 &&
            int.TryParse(rawDate[..4], out var year) &&
            int.TryParse(rawDate[4..6], out var month) &&
            int.TryParse(rawDate[6..8], out var day))
        {
            return $"{year:D4}-{month:D2}-{day:D2}";
        }

        return rawDate.Trim();
    }

    public static string BuildDiagnosticReport(DriverInspectionResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("KDB MOBILE TOOL — Windows Driver Diagnostic Report");
        sb.AppendLine($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Scan Status: {(result.Success ? "Success" : "Failed")} — {result.Message}");
        sb.AppendLine($"Summary: Total={result.TotalDevices}, Healthy={result.HealthyCount}, Missing={result.MissingCount}, Problematic={result.ProblematicCount}");
        sb.AppendLine(new string('-', 72));

        foreach (var d in result.Drivers)
        {
            sb.AppendLine($"Device: {d.DeviceName} [{d.OemCategory}]");
            sb.AppendLine($"  Hardware ID : {d.HardwareId}");
            sb.AppendLine($"  Role        : {d.InterfaceRoleDisplay}");
            sb.AppendLine($"  Status      : {d.Status.StatusText}");
            sb.AppendLine($"  Provider    : {d.DriverProvider} | Version: {d.DriverVersion} | Date: {d.DriverDate}");
            sb.AppendLine($"  INF / Sign  : {d.InfName} | {d.DigitalSignatureDisplay}");
            if (d.Guidance is not null)
            {
                sb.AppendLine($"  Guidance    : {d.Guidance.RecommendedSource}");
            }
            sb.AppendLine();
        }

        return sb.ToString();
    }
}
