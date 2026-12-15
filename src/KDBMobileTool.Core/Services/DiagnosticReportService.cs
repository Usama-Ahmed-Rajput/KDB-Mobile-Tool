using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Generates sanitized read-only diagnostic reports in JSON and Markdown formats.
/// </summary>
public sealed partial class DiagnosticReportService : IDiagnosticReportService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"(?i)(password|passwd|token|secret|private[_\s-]?key|api[_\s-]?key|auth[_\s-]?header)\s*[:=]\s*\S+", RegexOptions.CultureInvariant)]
    private static partial Regex SensitivePatternRegex();

    private readonly ISettingsService _settingsService;

    public DiagnosticReportService(ISettingsService settingsService)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
    }

    public DiagnosticReport BuildReport(
        UnifiedDeviceInfo? device,
        IReadOnlyList<SerialPortInfo>? correlatedPorts = null,
        IReadOnlyList<string>? extraWarnings = null,
        DiagnosticSessionSummary? diagnosticSession = null,
        FirmwarePackageMetadata? inspectedFirmware = null,
        CompatibilityCheckResult? firmwareCompatibility = null)
    {
        var warnings = new List<string>();
        var unavailable = new List<string>();

        if (extraWarnings is not null)
        {
            foreach (var warning in extraWarnings)
            {
                if (!string.IsNullOrWhiteSpace(warning))
                {
                    warnings.Add(SanitizeText(warning));
                }
            }
        }

        if (device is null)
        {
            warnings.Add("No mobile device was selected or connected when the report was generated.");
            unavailable.AddRange(["DeviceIdentity", "Manufacturer", "Model", "SerialNumber", "Chipset", "AdbStatus", "FastbootStatus", "DriverHealth"]);

            return new DiagnosticReport
            {
                GeneratedAt = DateTimeOffset.UtcNow,
                ApplicationVersion = _settingsService.Current.Version,
                DeviceIdentity = "No Device Connected",
                CorrelatedPorts = correlatedPorts?.Where(p => p.IsMobileRelevant).ToList() ?? [],
                Warnings = warnings,
                UnavailableFields = unavailable,
                OverallHealth = diagnosticSession?.OverallHealthDisplay ?? "Disconnected",
                DetailedFindings = SanitizeFindings(diagnosticSession?.Findings),
                InspectedFirmware = SanitizeFirmware(inspectedFirmware),
                FirmwareCompatibility = SanitizeCompatibility(firmwareCompatibility)
            };
        }

        if (device.Manufacturer == "Unknown") unavailable.Add("Manufacturer");
        if (device.Model == "Unknown") unavailable.Add("Model");
        if (device.SerialNumber == "Unknown") unavailable.Add("SerialNumber");
        if (device.ChipsetInfo.Platform == "Unknown") unavailable.Add("Chipset.Platform");
        if (device.ChipsetInfo.Board == "Unknown") unavailable.Add("Chipset.Board");
        if (device.ChipsetInfo.BootloaderState == "Unknown") unavailable.Add("Chipset.BootloaderState");
        if (device.AdbInfo is null) unavailable.Add("AdbInfo");
        if (device.FastbootInfo is null) unavailable.Add("FastbootInfo");
        if (device.DriverInfo is null) unavailable.Add("DriverInfo");

        if (device.ConnectionMode == UnifiedConnectionMode.AdbUnauthorized)
        {
            warnings.Add("ADB authorization pending: accept the RSA debugging prompt on the device.");
        }
        else if (device.ConnectionMode == UnifiedConnectionMode.AdbOffline)
        {
            warnings.Add("ADB device is offline: reconnect USB cable or restart ADB server.");
        }

        if (device.DriverInfo is { Status.Health: not DriverHealthStatus.Healthy } driverInfo)
        {
            warnings.Add($"Driver issue detected: {SanitizeText(driverInfo.Status.StatusText)}");
        }

        var ports = new List<SerialPortInfo>();
        if (device.SerialPortInfo is not null)
        {
            ports.Add(device.SerialPortInfo);
        }

        if (correlatedPorts is not null)
        {
            foreach (var port in correlatedPorts)
            {
                if (port.IsMobileRelevant &&
                    !ports.Any(p => p.PortName.Equals(port.PortName, StringComparison.OrdinalIgnoreCase)))
                {
                    ports.Add(port);
                }
            }
        }

        return new DiagnosticReport
        {
            GeneratedAt = DateTimeOffset.UtcNow,
            ApplicationVersion = _settingsService.Current.Version,
            DeviceIdentity = SanitizeText(device.DisplayName),
            Manufacturer = SanitizeText(device.Manufacturer),
            Model = SanitizeText(device.Model),
            SerialNumber = SanitizeText(device.SerialNumber),
            ConnectionMode = device.ConnectionModeDisplay,
            Chipset = device.ChipsetInfo,
            UsbStatus = device.UsbStatusDisplay,
            AdbStatus = device.AdbStatusDisplay,
            FastbootStatus = device.FastbootStatusDisplay,
            DriverHealth = SanitizeText(device.DriverHealthDisplay),
            CorrelatedPorts = ports,
            FirstDetectedAt = device.FirstDetectedAt,
            LastUpdatedAt = device.LastUpdatedAt,
            Warnings = warnings,
            UnavailableFields = unavailable,
            OverallHealth = diagnosticSession?.OverallHealthDisplay ?? "Unknown",
            DetailedFindings = SanitizeFindings(diagnosticSession?.Findings),
            InspectedFirmware = SanitizeFirmware(inspectedFirmware),
            FirmwareCompatibility = SanitizeCompatibility(firmwareCompatibility)
        };
    }

    private static FirmwarePackageMetadata? SanitizeFirmware(FirmwarePackageMetadata? fw)
    {
        if (fw is null) return null;
        return fw with
        {
            FilePath = SanitizeText(fw.FileName),
            BuildFingerprint = SanitizeText(fw.BuildFingerprint),
            Issues = fw.Issues.Select(i => i with { Message = SanitizeText(i.Message) }).ToList(),
            RawProperties = fw.RawProperties.ToDictionary(k => k.Key, v => SanitizeText(v.Value))
        };
    }

    private static CompatibilityCheckResult? SanitizeCompatibility(CompatibilityCheckResult? comp)
    {
        if (comp is null) return null;
        return comp with
        {
            Explanation = SanitizeText(comp.Explanation),
            ConflictingProperties = comp.ConflictingProperties.Select(SanitizeText).ToList()
        };
    }

    private static IReadOnlyList<DiagnosticRuleResult> SanitizeFindings(IReadOnlyList<DiagnosticRuleResult>? findings)
    {
        if (findings is null || findings.Count == 0)
        {
            return Array.Empty<DiagnosticRuleResult>();
        }

        return findings.Select(f => f with
        {
            Description = SanitizeText(f.Description),
            Evidence = SanitizeText(f.Evidence),
            RecommendedAction = SanitizeText(f.RecommendedAction)
        }).ToList();
    }

    public string FormatAsJson(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, JsonOptions);
    }

    public string FormatAsMarkdown(DiagnosticReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var sb = new StringBuilder();
        sb.AppendLine("# KDB MOBILE TOOL — Device Diagnostic Report");
        sb.AppendLine();
        sb.AppendLine($"- **Generated (UTC)**: {report.GeneratedAt:yyyy-MM-dd HH:mm:ss} UTC");
        sb.AppendLine($"- **Application Version**: {report.ApplicationVersion}");
        sb.AppendLine($"- **Device Identity**: {report.DeviceIdentity}");
        sb.AppendLine($"- **Manufacturer**: {report.Manufacturer}");
        sb.AppendLine($"- **Model**: {report.Model}");
        sb.AppendLine($"- **Serial Number**: {report.SerialNumber}");
        sb.AppendLine($"- **Connection Mode**: {report.ConnectionMode}");
        sb.AppendLine($"- **Overall Health**: {report.OverallHealth}");
        sb.AppendLine();
        sb.AppendLine("## Transport & Driver Status");
        sb.AppendLine($"- **USB Status**: {report.UsbStatus}");
        sb.AppendLine($"- **ADB Status**: {report.AdbStatus}");
        sb.AppendLine($"- **Fastboot Status**: {report.FastbootStatus}");
        sb.AppendLine($"- **Driver Health**: {report.DriverHealth}");
        sb.AppendLine();
        sb.AppendLine("## Chipset & Bootloader Information");
        sb.AppendLine($"- **Chipset Vendor**: {report.Chipset.Vendor}");
        sb.AppendLine($"- **Platform**: {report.Chipset.Platform}");
        sb.AppendLine($"- **Board / Hardware**: {report.Chipset.Board}");
        sb.AppendLine($"- **Bootloader State**: {report.Chipset.BootloaderState}");
        sb.AppendLine($"- **Serial Port**: {report.Chipset.SerialPortName}");
        sb.AppendLine($"- **Source**: {report.Chipset.Source}");
        sb.AppendLine();
        sb.AppendLine("## Correlated COM Ports");
        if (report.CorrelatedPorts.Count == 0)
        {
            sb.AppendLine("- None detected");
        }
        else
        {
            foreach (var port in report.CorrelatedPorts)
            {
                sb.AppendLine($"- **{port.PortName}**: {SanitizeText(port.Description)} [{port.Category}]");
            }
        }

        sb.AppendLine();
        sb.AppendLine("## Detection Timestamps");
        sb.AppendLine($"- **First Detected**: {(report.FirstDetectedAt.HasValue ? report.FirstDetectedAt.Value.ToString("yyyy-MM-dd HH:mm:ss zzz") : "Unavailable")}");
        sb.AppendLine($"- **Last Updated**: {(report.LastUpdatedAt.HasValue ? report.LastUpdatedAt.Value.ToString("yyyy-MM-dd HH:mm:ss zzz") : "Unavailable")}");
        sb.AppendLine();

        if (report.Warnings.Count > 0)
        {
            sb.AppendLine("## Warnings");
            foreach (var warning in report.Warnings)
            {
                sb.AppendLine($"- {SanitizeText(warning)}");
            }
            sb.AppendLine();
        }

        if (report.UnavailableFields.Count > 0)
        {
            sb.AppendLine("## Unavailable Fields");
            sb.AppendLine($"- {string.Join(", ", report.UnavailableFields)}");
        }

        if (report.DetailedFindings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Diagnostic Findings");
            foreach (var f in report.DetailedFindings)
            {
                sb.AppendLine($"- **[{f.Severity}] {f.CheckId} ({f.Category})**: {SanitizeText(f.Description)}");
                sb.AppendLine($"  - Evidence: {SanitizeText(f.Evidence)}");
                sb.AppendLine($"  - Recommendation: {SanitizeText(f.RecommendedAction)}");
            }
        }

        if (report.InspectedFirmware is { } fw)
        {
            sb.AppendLine();
            sb.AppendLine("## Firmware Analysis & Compatibility");
            sb.AppendLine($"- **Package**: {SanitizeText(fw.FileName)} ({fw.FormatDisplay})");
            sb.AppendLine($"- **Integrity**: {SanitizeText(fw.IntegrityStatus)}");
            sb.AppendLine($"- **Target**: {SanitizeText(fw.Manufacturer)} / {SanitizeText(fw.Model)} (Board: {SanitizeText(fw.BoardOrPlatformDisplay)})");
            sb.AppendLine($"- **Android / Security Patch**: {SanitizeText(fw.AndroidVersion)} / {SanitizeText(fw.SecurityPatchLevel)}");
            if (report.FirmwareCompatibility is { } comp)
            {
                sb.AppendLine($"- **Compatibility Verdict**: {comp.VerdictDisplay} (Score: {comp.ScoreDisplay})");
                sb.AppendLine($"- **Explanation**: {SanitizeText(comp.Explanation)}");
            }
        }

        return sb.ToString();
    }

    private static string SanitizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "Unknown";
        }

        return SensitivePatternRegex().Replace(input, "$1=[REDACTED]");
    }
}
