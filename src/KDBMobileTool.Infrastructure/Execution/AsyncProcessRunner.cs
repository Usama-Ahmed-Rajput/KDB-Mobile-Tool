using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Execution;

/// <summary>
/// Asynchronous process runner using <see cref="ProcessStartInfo.ArgumentList"/> (no shell),
/// concurrent stdout/stderr draining to avoid deadlocks, and full process-tree termination on timeout/cancellation.
/// </summary>
public sealed class AsyncProcessRunner : IProcessRunner
{
    public async Task<ProcessExecutionResult> ExecuteAsync(
        ProcessExecutionOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.FileName))
        {
            return new ProcessExecutionResult(
                ExitCode: -1,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                Duration: TimeSpan.Zero,
                StartFailed: true,
                ErrorMessage: "Executable path is empty.");
        }

        if (Path.IsPathRooted(options.FileName) && !File.Exists(options.FileName))
        {
            return new ProcessExecutionResult(
                ExitCode: -1,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                Duration: TimeSpan.Zero,
                StartFailed: true,
                ErrorMessage: $"Executable not found: {options.FileName}");
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new ProcessExecutionResult(
                ExitCode: -1,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                Duration: TimeSpan.Zero,
                WasCancelled: true,
                ErrorMessage: "Operation was cancelled before process startup.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = options.FileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(options.WorkingDirectory))
        {
            startInfo.WorkingDirectory = options.WorkingDirectory;
        }

        foreach (var arg in options.Arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        var stopwatch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = startInfo };

        try
        {
            if (!process.Start())
            {
                stopwatch.Stop();
                return new ProcessExecutionResult(
                    ExitCode: -1,
                    StandardOutput: string.Empty,
                    StandardError: string.Empty,
                    Duration: stopwatch.Elapsed,
                    StartFailed: true,
                    ErrorMessage: $"Failed to start process '{options.FileName}'.");
            }
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            stopwatch.Stop();
            return new ProcessExecutionResult(
                ExitCode: -1,
                StandardOutput: string.Empty,
                StandardError: string.Empty,
                Duration: stopwatch.Elapsed,
                StartFailed: true,
                ErrorMessage: ex.Message);
        }

        using var timeoutCts = options.Timeout > TimeSpan.Zero && options.Timeout != Timeout.InfiniteTimeSpan
            ? new CancellationTokenSource(options.Timeout)
            : new CancellationTokenSource();
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        // Drain stdout and stderr concurrently before WaitForExitAsync to prevent pipe buffer deadlocks.
        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        var timedOut = false;
        var wasCancelled = false;

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
            wasCancelled = cancellationToken.IsCancellationRequested;
            TryKillProcessTree(process);
        }

        // Wait briefly for stream readers to finish after process exit/kill.
        var stdout = await AwaitStreamSafelyAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await AwaitStreamSafelyAsync(stderrTask).ConfigureAwait(false);

        stopwatch.Stop();

        var exitCode = !timedOut && !wasCancelled ? process.ExitCode : -1;
        string? errorMessage = timedOut
            ? $"Process timed out after {options.Timeout.TotalSeconds:0.#}s."
            : wasCancelled
                ? "Process execution was cancelled."
                : null;

        return new ProcessExecutionResult(
            ExitCode: exitCode,
            StandardOutput: stdout,
            StandardError: stderr,
            Duration: stopwatch.Elapsed,
            TimedOut: timedOut,
            WasCancelled: wasCancelled,
            StartFailed: false,
            ErrorMessage: errorMessage);
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Ignore race if process exited concurrently.
        }
    }

    private static async Task<string> AwaitStreamSafelyAsync(Task<string> streamTask)
    {
        try
        {
            return await streamTask.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch
        {
            return string.Empty;
        }
    }
}
