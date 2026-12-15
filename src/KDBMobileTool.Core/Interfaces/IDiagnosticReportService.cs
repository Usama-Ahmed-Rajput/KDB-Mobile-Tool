using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Builds and formats structured read-only diagnostic reports in JSON or Markdown/TXT.
/// </summary>
public interface IDiagnosticReportService
{
    DiagnosticReport BuildReport(
        UnifiedDeviceInfo? device,
        IReadOnlyList<SerialPortInfo>? correlatedPorts = null,
        IReadOnlyList<string>? extraWarnings = null,
        DiagnosticSessionSummary? diagnosticSession = null,
        FirmwarePackageMetadata? inspectedFirmware = null,
        CompatibilityCheckResult? firmwareCompatibility = null);

    string FormatAsJson(DiagnosticReport report);
    string FormatAsMarkdown(DiagnosticReport report);
}
