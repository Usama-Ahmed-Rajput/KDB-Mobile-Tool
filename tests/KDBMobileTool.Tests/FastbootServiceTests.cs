using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class FastbootServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-fastboot-test-{Guid.NewGuid():N}");

    public FastbootServiceTests()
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

    private sealed class StubLocator(PlatformToolLocation fastbootLocation) : IPlatformToolsLocator
    {
        public PlatformToolLocation LocateAdb() => new(false, null, "Not found");
        public PlatformToolLocation LocateFastboot() => fastbootLocation;
    }

    [Fact]
    public async Task MissingFastbootExecutable_ReturnsUnavailableVersionAndFailureResult()
    {
        var runner = new MockProcessRunner((_, _) => throw new InvalidOperationException("Should not run"));
        var service = new FastbootService(
            new StubLocator(new PlatformToolLocation(false, null, "fastboot.exe not found")),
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
    public async Task EnumerateDevicesAsync_HandlesEmptyList_SingleDevice_AndMultipleDevices()
    {
        var runnerEmpty = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(0, string.Empty, string.Empty, TimeSpan.FromMilliseconds(5))));
        var serviceEmpty = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            runnerEmpty,
            new FileAppLogger(_tempDir));
        var emptyRes = await serviceEmpty.EnumerateDevicesAsync();
        Assert.True(emptyRes.Success);
        Assert.Empty(emptyRes.Devices);

        var runnerSingle = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(0, "FB001\tfastboot\n", string.Empty, TimeSpan.FromMilliseconds(5))));
        var serviceSingle = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            runnerSingle,
            new FileAppLogger(_tempDir));
        var singleRes = await serviceSingle.EnumerateDevicesAsync();
        Assert.True(singleRes.Success);
        Assert.Single(singleRes.Devices);
        Assert.Equal("FB001", singleRes.Devices[0].Serial);

        var runnerMulti = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(0, "FB001\tfastboot\nFB002\tfastboot\n", string.Empty, TimeSpan.FromMilliseconds(5))));
        var serviceMulti = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            runnerMulti,
            new FileAppLogger(_tempDir));
        var multiRes = await serviceMulti.EnumerateDevicesAsync();
        Assert.True(multiRes.Success);
        Assert.Equal(2, multiRes.Devices.Count);
    }

    [Fact]
    public void FastbootParser_HandlesDuplicateSerials_AndBothStdoutAndStderrGetVar()
    {
        var devices = FastbootParser.ParseDevicesOutput("SER1\tfastboot\nSER1\tfastboot\nSER2\tfastboot\n");
        Assert.Equal(2, devices.Count);

        var fromStderr = FastbootParser.ParseGetVarValue("product", string.Empty, "product: bluejay\nFinished. Total time: 0.002s");
        Assert.Equal("bluejay", fromStderr);

        var fromStdout = FastbootParser.ParseGetVarValue("current-slot", "current-slot: a\n", string.Empty);
        Assert.Equal("a", fromStdout);

        var withBootloaderPrefix = FastbootParser.ParseGetVarValue("unlocked", string.Empty, "(bootloader) unlocked: no\nOKAY");
        Assert.Equal("Locked", FastbootParser.FormatUnlockedState(withBootloaderPrefix));
    }

    [Fact]
    public async Task ReadDeviceInfoAsync_ReadsAllBootloaderVariablesFromStderrAndStdout()
    {
        var runner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            return args switch
            {
                "-s FB123 getvar product" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "product: panther\nFinished.", TimeSpan.FromMilliseconds(5))),
                "-s FB123 getvar unlocked" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "unlocked: yes\nFinished.", TimeSpan.FromMilliseconds(5))),
                "-s FB123 getvar current-slot" => Task.FromResult(new ProcessExecutionResult(0, "current-slot: b\n", string.Empty, TimeSpan.FromMilliseconds(5))),
                "-s FB123 getvar slot-count" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "slot-count: 2\nFinished.", TimeSpan.FromMilliseconds(5))),
                "-s FB123 getvar version-bootloader" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "version-bootloader: cloudripper-14.0\nFinished.", TimeSpan.FromMilliseconds(5))),
                _ => Task.FromResult(new ProcessExecutionResult(1, string.Empty, "unknown arg", TimeSpan.FromMilliseconds(5)))
            };
        });

        var service = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));

        var info = await service.ReadDeviceInfoAsync("FB123");
        Assert.NotNull(info);
        Assert.Equal("panther", info.Product);
        Assert.Equal("Unlocked", info.UnlockedState);
        Assert.Equal("b", info.CurrentSlot);
        Assert.Equal("2", info.SlotCount);
        Assert.Equal("cloudripper-14.0", info.BootloaderVersion);
    }

    [Fact]
    public async Task EnumerateDevicesAsync_HandlesNonZeroExit_Timeout_Cancellation_AndDisconnect()
    {
        var nonZeroRunner = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(1, string.Empty, "fastboot error", TimeSpan.FromMilliseconds(5))));
        var s1 = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            nonZeroRunner,
            new FileAppLogger(_tempDir));
        var r1 = await s1.EnumerateDevicesAsync();
        Assert.False(r1.Success);

        var timeoutRunner = new MockProcessRunner((_, _) => Task.FromResult(
            new ProcessExecutionResult(-1, string.Empty, string.Empty, TimeSpan.FromSeconds(8), TimedOut: true, ErrorMessage: "Process timed out.")));
        var s2 = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            timeoutRunner,
            new FileAppLogger(_tempDir));
        var r2 = await s2.EnumerateDevicesAsync();
        Assert.False(r2.Success);
        Assert.Contains("timed out", r2.Message, StringComparison.OrdinalIgnoreCase);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelRunner = new MockProcessRunner((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new ProcessExecutionResult(0, string.Empty, string.Empty, TimeSpan.Zero));
        });
        var s3 = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            cancelRunner,
            new FileAppLogger(_tempDir));
        await Assert.ThrowsAsync<OperationCanceledException>(() => s3.EnumerateDevicesAsync(cancellationToken: cts.Token));

        // Disconnect during getvar
        var disconnectRunner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            if (args == "devices")
            {
                return Task.FromResult(new ProcessExecutionResult(0, "FB_GONE\tfastboot\n", string.Empty, TimeSpan.FromMilliseconds(5)));
            }

            return Task.FromResult(new ProcessExecutionResult(1, string.Empty, "< waiting for any device >", TimeSpan.FromMilliseconds(5)));
        });
        var s4 = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            disconnectRunner,
            new FileAppLogger(_tempDir));
        var r4 = await s4.EnumerateDevicesAsync(fetchDetails: true);
        Assert.True(r4.Success);
        Assert.Empty(r4.Devices);
    }

    [Fact]
    public async Task FastbootWorkspaceViewModel_PopulatesAndReadsSelectedDeviceInfo()
    {
        var runner = new MockProcessRunner((opts, _) =>
        {
            var args = string.Join(' ', opts.Arguments);
            return args switch
            {
                "--version" => Task.FromResult(new ProcessExecutionResult(0, "fastboot version 35.0.2-12147458\n", string.Empty, TimeSpan.FromMilliseconds(5))),
                "devices" => Task.FromResult(new ProcessExecutionResult(0, "FB999\tfastboot\n", string.Empty, TimeSpan.FromMilliseconds(5))),
                "-s FB999 getvar product" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "product: lynx\n", TimeSpan.FromMilliseconds(5))),
                "-s FB999 getvar unlocked" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "unlocked: no\n", TimeSpan.FromMilliseconds(5))),
                "-s FB999 getvar current-slot" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "current-slot: a\n", TimeSpan.FromMilliseconds(5))),
                "-s FB999 getvar slot-count" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "slot-count: 2\n", TimeSpan.FromMilliseconds(5))),
                "-s FB999 getvar version-bootloader" => Task.FromResult(new ProcessExecutionResult(0, string.Empty, "version-bootloader: lynx-14.0\n", TimeSpan.FromMilliseconds(5))),
                _ => Task.FromResult(new ProcessExecutionResult(0, string.Empty, string.Empty, TimeSpan.FromMilliseconds(5)))
            };
        });

        var service = new FastbootService(
            new StubLocator(new PlatformToolLocation(true, @"C:\Tools\fastboot.exe", "Settings")),
            runner,
            new FileAppLogger(_tempDir));
        var vm = new FastbootWorkspaceViewModel(service, new FakeDispatcherService());

        await vm.InitializeAsync();
        Assert.True(vm.IsFastbootAvailable);
        Assert.Single(vm.Devices);
        Assert.NotNull(vm.SelectedDevice);

        await vm.ReadDeviceInfoCommand.ExecuteAsync(null);
        Assert.Equal("lynx", vm.SelectedDevice.Product);
        Assert.Equal("Locked", vm.SelectedDevice.UnlockedState);
        Assert.Equal("a", vm.SelectedDevice.CurrentSlot);
    }
}
