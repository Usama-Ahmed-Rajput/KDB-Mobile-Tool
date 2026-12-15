using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Read-only device intelligence and modular diagnostic engine.
/// Evaluates identification confidence, hardware provenance, conflicts, and technician recommendations.
/// </summary>
public interface IDeviceIntelligenceService
{
    DeviceIntelligenceResult Analyze(UnifiedDeviceInfo? device);

    Task<DeviceIntelligenceResult> AnalyzeAsync(
        UnifiedDeviceInfo? device,
        CancellationToken cancellationToken = default);
}
