namespace KDBMobileTool.Core.Models;

/// <summary>
/// Options for executing an external process safely without shell invocation.
/// </summary>
public sealed record ProcessExecutionOptions
{
    public required string FileName { get; init; }
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();
    public string? WorkingDirectory { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);
}

/// <summary>
/// Standardized result returned by <see cref="Interfaces.IProcessRunner"/>.
/// </summary>
public sealed record ProcessExecutionResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    TimeSpan Duration,
    bool TimedOut = false,
    bool WasCancelled = false,
    bool StartFailed = false,
    string? ErrorMessage = null)
{
    public bool IsSuccess => !StartFailed && !TimedOut && !WasCancelled && ExitCode == 0;
}
