using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Modular read-only diagnostic rule engine evaluating USB, ADB, Fastboot, Driver, Chipset, Metadata, and OEM state.
/// </summary>
public interface IDiagnosticRuleEngine
{
    bool IsScanning { get; }

    Task<DiagnosticSessionSummary> EvaluateAsync(
        UnifiedDeviceInfo? device,
        CancellationToken cancellationToken = default);
}
