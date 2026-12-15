using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class AdbServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-adb-test-{Guid.NewGuid():N}");

    public AdbServiceTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class MockProcessRunner : IProcessRunner
    {
        private readonly Func<ProcessExecutionOptions, CancellationToken, Task<ProcessExecutionResult>> _handler;
        public List<IReadOnlyList<string>> RecordedCalls { get; } = [];

        public MockProcessRunner(Func<ProcessExecutionOptions, CancellationToken, Task<ProcessExecutionResult>> handler)
        {
            _handler = handler;
        }

        public Task<ProcessExecutionResult> ExecuteAsync(ProcessExecutionOptions options, CancellationToken cancellationToken = default)
        {
            RecordedCalls.Add(options.Arguments);
            return _handler(options, cancellationToken);
        }
    }

    private sealed class StubLocator(PlatformToolLocation adbLocation) : IPlatformToolsLocator
    {
        public PlatformToolLocation LocateAdb() => adbLocation;
        public PlatformToolLocation LocateFastboot() => new(false, null, "Not found");
    }

    [Fact]
    public async Task MissingAdbExecutable_ReturnsUnavailableVersionAndFailureResult()
    {
        var runner = new MockProcessRunner((_, _) => throw new InvalidOperationException("Should not run"));
        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(false, null, "adb.exe not found")),
            runner,
            new FileAppLogger(_tempDir));

        var version = await service.GetVersionAsync();
        Assert.False(version.IsInstalled);
        Assert.Null(version.ExecutablePath);

        var enumResult = await service.EnumerateDevicesAsync();
        Assert.False(enumResult.Success);
        Assert.Empty(enumResult.Devices);
        Assert.Empty(runner.RecordedCalls);
    }

    [Fact]
    public async Task GetVersionAsync_ParsesAdbVersion()
    {
        var runner = new MockProcessRunner((_, _) => Task.FromResult(new ProcessExecutionResult(
            0,
            "Android Debug Bridge version 1.0.41\nVersion 35.0.2-12147458\nInstalled as C:\\Tools\\adb.exe",
            string.Empty,
            TimeSpan.FromMilliseconds(25))));

        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var version = await service.GetVersionAsync();
        Assert.True(version.IsInstalled);
        Assert.Equal("Android Debug Bridge version 1.0.41", version.VersionText);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_HandlesEmptyDeviceList()
    {
        var runner = new MockProcessRunner((_, _) => Task.FromResult(new ProcessExecutionResult(
            0,
            "List of devices attached\n\n",
            string.Empty,
            TimeSpan.FromMilliseconds(15))));

        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var result = await service.EnumerateDevicesAsync();
        Assert.True(result.Success);
        Assert.Empty(result.Devices);
        Assert.True(result.IsServerRunning);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_SingleAuthorizedDevice_ReadsProperties()
    {
        var runner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            var stdout = args switch
            {
                "devices -l" => "List of devices attached\nR58N12345\tdevice product:a51 model:SM_A515F device:a51 transport_id:1\n",
                "-s R58N12345 get-serialno" => "R58N12345\n",
                "-s R58N12345 shell getprop ro.product.manufacturer" => "samsung\n",
                "-s R58N12345 shell getprop ro.product.model" => "SM-A515F\n",
                "-s R58N12345 shell getprop ro.product.device" => "a51\n",
                "-s R58N12345 shell getprop ro.build.version.release" => "13\n",
                "-s R58N12345 shell getprop ro.build.version.sdk" => "33\n",
                _ => string.Empty
            };
            return Task.FromResult(new ProcessExecutionResult(0, stdout, string.Empty, TimeSpan.FromMilliseconds(10)));
        });

        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var result = await service.EnumerateDevicesAsync(fetchProperties: true);
        Assert.True(result.Success);
        var device = Assert.Single(result.Devices);
        Assert.Equal("R58N12345", device.Serial);
        Assert.True(device.IsAuthorized);
        Assert.Equal("samsung", device.Manufacturer);
        Assert.Equal("SM-A515F", device.Model);
        Assert.Equal("a51", device.DeviceCodename);
        Assert.Equal("13", device.AndroidVersion);
        Assert.Equal("33", device.SdkVersion);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_HandlesMultipleStates_AndNeverQueriesUnauthorized()
    {
        var runner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            if (args == "devices -l")
            {
                return Task.FromResult(new ProcessExecutionResult(
                    0,
                    "List of devices attached\n" +
                    "SER_UNAUTH\tunauthorized\n" +
                    "SER_OFFLINE\toffline\n" +
                    "SER_RECOV\trecovery\n" +
                    "SER_SIDELOAD\tsideload\n",
                    string.Empty,
                    TimeSpan.FromMilliseconds(10)));
            }

            throw new InvalidOperationException($"Should not query properties for non-authorized device: {args}");
        });

        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var result = await service.EnumerateDevicesAsync(fetchProperties: true);
        Assert.True(result.Success);
        Assert.Equal(4, result.Devices.Count);
        Assert.All(result.Devices, d => Assert.False(d.IsAuthorized));
        Assert.Contains(result.Devices, d => d.State == AdbDeviceState.Unauthorized);
        Assert.Contains(result.Devices, d => d.State == AdbDeviceState.Offline);
        Assert.Contains(result.Devices, d => d.State == AdbDeviceState.Recovery);
        Assert.Contains(result.Devices, d => d.State == AdbDeviceState.Sideload);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_HandlesDisconnectDuringPropertyQuery_AndDuplicates()
    {
        var parsed = AdbParser.ParseDevicesOutput(
            "List of devices attached\nSER1\tunauthorized\nSER1\tdevice model:Pixel_7\nSER2\tdevice\n");
        Assert.Equal(2, parsed.Count);
        Assert.True(parsed.First(d => d.Serial == "SER1").IsAuthorized);

        var runner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            if (args == "devices -l")
            {
                return Task.FromResult(new ProcessExecutionResult(
                    0,
                    "List of devices attached\nSER_GONE\tdevice\n",
                    string.Empty,
                    TimeSpan.FromMilliseconds(10)));
            }

            // Simulate disconnect during get-serialno
            return Task.FromResult(new ProcessExecutionResult(1, string.Empty, "error: device 'SER_GONE' not found", TimeSpan.FromMilliseconds(5)));
        });

        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var result = await service.EnumerateDevicesAsync(fetchProperties: true);
        Assert.True(result.Success);
        Assert.Empty(result.Devices);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_HandlesNonZeroExit_Timeout_AndCancellation()
    {
        var nonZeroRunner = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(1, string.Empty, "adb server version mismatch", TimeSpan.FromMilliseconds(5))));
        var service1 = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            nonZeroRunner,
            new FileAppLogger(_tempDir));
        var r1 = await service1.EnumerateDevicesAsync();
        Assert.False(r1.Success);
        Assert.Contains("mismatch", r1.Message);

        var timeoutRunner = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(-1, string.Empty, string.Empty, TimeSpan.FromSeconds(15), TimedOut: true, ErrorMessage: "Process timed out.")));
        var service2 = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            timeoutRunner,
            new FileAppLogger(_tempDir));
        var r2 = await service2.EnumerateDevicesAsync();
        Assert.False(r2.Success);
        Assert.Contains("timed out", r2.Message, StringComparison.OrdinalIgnoreCase);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelRunner = new MockProcessRunner((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new ProcessExecutionResult(0, string.Empty, string.Empty, TimeSpan.Zero));
        });
        var service3 = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            cancelRunner,
            new FileAppLogger(_tempDir));
        await Assert.ThrowsAsync<OperationCanceledException>(() => service3.EnumerateDevicesAsync(cancellationToken: cts.Token));
    }

    [Fact]
    public async Task AdbWorkspaceViewModel_StopServer_RequiresConfirmation()
    {
        var runner = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(0, string.Empty, string.Empty, TimeSpan.FromMilliseconds(10))));
        var service = new AdbService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\adb.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var denyConfirm = new FakeConfirmationService(false);
        var vmDeny = new AdbWorkspaceViewModel(service, new FakeDispatcherService(), denyConfirm);
        await vmDeny.StopServerCommand.ExecuteAsync(null);
        Assert.Empty(runner.RecordedCalls);

        var allowConfirm = new FakeConfirmationService(true);
        var vmAllow = new AdbWorkspaceViewModel(service, new FakeDispatcherService(), allowConfirm);
        await vmAllow.StopServerCommand.ExecuteAsync(null);
        Assert.Single(runner.RecordedCalls);
        Assert.Equal("kill-server", runner.RecordedCalls[0][0]);
    }

    private sealed class FakeConfirmationService(bool answer) : IConfirmationService
    {
        public bool Confirm(string title, string message) => answer;
    }
}
