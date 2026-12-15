using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Mandatory safety and authorization preflight gate for servicing workflows.
/// </summary>
public interface IServicingPreflightGuard
{
    Task<ServicingPreflightResult> EvaluateAsync(
        ServicingPreflightRequest request,
        CancellationToken cancellationToken = default);
}
