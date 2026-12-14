using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Executes external tool processes asynchronously with separate stdout/stderr capture,
/// timeout enforcement, and cancellation support.
/// </summary>
public interface IProcessRunner
{
    Task<ProcessExecutionResult> ExecuteAsync(
        ProcessExecutionOptions options,
        CancellationToken cancellationToken = default);
}
