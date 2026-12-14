using KDBMobileTool.Core.Models;
using KDBMobileTool.Infrastructure.Execution;

namespace KDBMobileTool.Tests;

public sealed class AsyncProcessRunnerTests
{
    private readonly AsyncProcessRunner _runner = new();

    private static string ResolveDotNetPath()
    {
        var defaultPath = @"C:\Program Files\dotnet\dotnet.exe";
        return File.Exists(defaultPath) ? defaultPath : "dotnet";
    }

    [Fact]
    public async Task ExecuteAsync_CapturesStdout_AndReturnsZeroExitCode()
    {
        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = ResolveDotNetPath(),
            Arguments = ["--version"],
            Timeout = TimeSpan.FromSeconds(10)
        });

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.StandardOutput));
        Assert.True(result.Duration >= TimeSpan.Zero);
    }

    [Fact]
    public async Task ExecuteAsync_CapturesNonZeroExitCode_AndStderr()
    {
        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = ResolveDotNetPath(),
            Arguments = ["--invalid-flag-that-does-not-exist"],
            Timeout = TimeSpan.FromSeconds(10)
        });

        Assert.False(result.IsSuccess);
        Assert.NotEqual(0, result.ExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.StandardError));
    }

    [Fact]
    public async Task ExecuteAsync_MissingExecutable_ReturnsStartFailed()
    {
        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = @"C:\NonExistent\kdb_missing_tool_xyz.exe"
        });

        Assert.False(result.IsSuccess);
        Assert.True(result.StartFailed);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task ExecuteAsync_Timeout_KillsProcessAndSetsTimedOut()
    {
        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = @"C:\Windows\System32\ping.exe",
            Arguments = ["-n", "10", "127.0.0.1"],
            Timeout = TimeSpan.FromMilliseconds(250)
        });

        Assert.False(result.IsSuccess);
        Assert.True(result.TimedOut);
        Assert.False(result.WasCancelled);
    }

    [Fact]
    public async Task ExecuteAsync_Cancellation_KillsProcessAndSetsWasCancelled()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));

        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = @"C:\Windows\System32\ping.exe",
            Arguments = ["-n", "10", "127.0.0.1"],
            Timeout = TimeSpan.FromSeconds(30)
        }, cts.Token);

        Assert.False(result.IsSuccess);
        Assert.True(result.WasCancelled);
    }

    [Fact]
    public async Task ExecuteAsync_LargeStdout_CompletesWithoutDeadlock()
    {
        var result = await _runner.ExecuteAsync(new ProcessExecutionOptions
        {
            FileName = @"C:\Windows\System32\driverquery.exe",
            Arguments = ["/FO", "CSV"],
            Timeout = TimeSpan.FromSeconds(15)
        });

        Assert.True(result.IsSuccess);
        Assert.True(result.StandardOutput.Length > 2048);
    }
}
