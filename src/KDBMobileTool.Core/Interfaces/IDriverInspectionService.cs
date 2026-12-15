using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Read-only Windows USB driver inspection and diagnostic report service.
/// Never installs or modifies drivers silently.
/// </summary>
public interface IDriverInspectionService
{
    Task<DriverInspectionResult> InspectDriversAsync(
        bool includeAllUsb = false,
        CancellationToken cancellationToken = default);

    string BuildDiagnosticReport(DriverInspectionResult result);
}

/// <summary>
/// Abstracts clipboard copy for testable ViewModels.
/// </summary>
public interface IClipboardService
{
    void SetText(string text);
}
