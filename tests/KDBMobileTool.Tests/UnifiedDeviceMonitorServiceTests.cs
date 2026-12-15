using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class UnifiedDeviceMonitorServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-unified-test-{Guid.NewGuid():N}");

    public UnifiedDeviceMonitorServiceTests()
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

    private sealed class MockAdbService : IAdbService
    {
        public Func<CancellationToken, Task<AdbOperationResult>>? EnumerateHandler { get; set; }
        public bool IsFound { get; set; } = true;

        public PlatformToolLocation LocateExecutable() =>
            IsFound ? new(true, @"C:\Tools\adb.exe", "Mock") : new(false, null, "Missing");

        public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtocolStatusInfo("ADB", "Ready", "Mock", IsFound));

        public Task<AdbVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdbVersionInfo(IsFound, @"C:\Tools\adb.exe", "Mock", "1.0.41"));

        public Task<AdbOperationResult> StartServerAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdbOperationResult(true, "OK", Array.Empty<AdbDeviceInfo>(), true));

        public Task<AdbOperationResult> StopServerAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AdbOperationResult(true, "OK", Array.Empty<AdbDeviceInfo>(), false));

        public Task<AdbOperationResult> EnumerateDevicesAsync(bool fetchProperties = true, CancellationToken cancellationToken = default) =>
            EnumerateHandler is not null
                ? EnumerateHandler(cancellationToken)
                : Task.FromResult(new AdbOperationResult(true, "0", Array.Empty<AdbDeviceInfo>(), true));
    }

    private sealed class MockFastbootService : IFastbootService
    {
        public Func<CancellationToken, Task<FastbootOperationResult>>? EnumerateHandler { get; set; }
        public bool IsFound { get; set; } = true;

        public PlatformToolLocation LocateExecutable() =>
            IsFound ? new(true, @"C:\Tools\fastboot.exe", "Mock") : new(false, null, "Missing");

        public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtocolStatusInfo("Fastboot", "Ready", "Mock", IsFound));

        public Task<FastbootVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new FastbootVersionInfo(IsFound, @"C:\Tools\fastboot.exe", "Mock", "35.0.2"));

        public Task<FastbootOperationResult> EnumerateDevicesAsync(bool fetchDetails = false, CancellationToken cancellationToken = default) =>
            EnumerateHandler is not null
                ? EnumerateHandler(cancellationToken)
                : Task.FromResult(new FastbootOperationResult(true, "0", Array.Empty<FastbootDeviceInfo>()));

        public Task<FastbootDeviceInfo?> ReadDeviceInfoAsync(string serial, CancellationToken cancellationToken = default) =>
            Task.FromResult<FastbootDeviceInfo?>(null);
    }

    [Fact]
    public async Task UsbArrivalAndRemoval_UpdatesUnifiedDevices()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(deviceMgr, new MockAdbService(), new MockFastbootService(), logger);

        var usb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_04E8&PID_6860\R58N111",
            Name = "SAMSUNG Mobile MTP Device",
            Manufacturer = "Samsung",
            PnpClass = "WPD",
            VendorId = "04E8",
            ProductId = "6860"
        };

        detector.SimulateArrival(usb);
        await monitor.RefreshAsync();

        var item = Assert.Single(monitor.Devices);
        Assert.Equal(UnifiedConnectionMode.UsbMtp, item.ConnectionMode);
        Assert.Equal("R58N111", item.SerialNumber);

        detector.SimulateRemoval(usb.DeviceId);
        await monitor.RefreshAsync();
        Assert.Empty(monitor.Devices);
    }

    [Fact]
    public async Task ModeTransitions_MtpToAdb_AuthTransition_AdbToFastboot_AndFastbootToUsb()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var adb = new MockAdbService();
        var fb = new MockFastbootService();

        var adbList = new List<AdbDeviceInfo>();
        var fbList = new List<FastbootDeviceInfo>();
        adb.EnumerateHandler = _ => Task.FromResult(new AdbOperationResult(true, "ok", adbList.ToList(), true));
        fb.EnumerateHandler = _ => Task.FromResult(new FastbootOperationResult(true, "ok", fbList.ToList()));

        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(deviceMgr, adb, fb, logger);

        // 1. MTP
        var mtpUsb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE1\SER123",
            Name = "Pixel MTP",
            Manufacturer = "Google",
            PnpClass = "WPD",
            VendorId = "18D1",
            ProductId = "4EE1"
        };
        detector.SimulateArrival(mtpUsb);
        await monitor.RefreshAsync();
        Assert.Equal(UnifiedConnectionMode.UsbMtp, Assert.Single(monitor.Devices).ConnectionMode);
        var originalFirstDetected = monitor.Devices[0].FirstDetectedAt;

        // 2. MTP -> ADB Unauthorized
        adbList.Add(new AdbDeviceInfo { Serial = "SER123", State = AdbDeviceState.Unauthorized });
        await monitor.RefreshAsync();
        Assert.Equal(UnifiedConnectionMode.AdbUnauthorized, Assert.Single(monitor.Devices).ConnectionMode);
        Assert.Equal(originalFirstDetected, monitor.Devices[0].FirstDetectedAt);

        // 3. ADB Unauthorized -> Authorized
        adbList.Clear();
        adbList.Add(new AdbDeviceInfo
        {
            Serial = "SER123",
            State = AdbDeviceState.Device,
            Manufacturer = "Google",
            Model = "Pixel 7",
            AndroidVersion = "14",
            SdkVersion = "34"
        });
        await monitor.RefreshAsync();
        var authDev = Assert.Single(monitor.Devices);
        Assert.Equal(UnifiedConnectionMode.Adb, authDev.ConnectionMode);
        Assert.Equal("Pixel 7", authDev.Model);

        // 4. ADB -> Fastboot
        adbList.Clear();
        fbList.Add(new FastbootDeviceInfo { Serial = "SER123", Product = "panther", UnlockedState = "Unlocked", HasDetails = true });
        await monitor.RefreshAsync();
        var fbDev = Assert.Single(monitor.Devices);
        Assert.Equal(UnifiedConnectionMode.Fastboot, fbDev.ConnectionMode);
        Assert.Equal("panther", fbDev.Model);

        // 5. Fastboot -> USB/MTP
        fbList.Clear();
        await monitor.RefreshAsync();
        Assert.Equal(UnifiedConnectionMode.UsbMtp, Assert.Single(monitor.Devices).ConnectionMode);
    }

    [Fact]
    public async Task MultipleDevices_DuplicateSuppression_AndStaleCleanup()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var adb = new MockAdbService();
        adb.EnumerateHandler = _ => Task.FromResult(new AdbOperationResult(true, "ok",
        [
            new AdbDeviceInfo { Serial = "A1", State = AdbDeviceState.Device, Manufacturer = "Google", Model = "Pixel" },
            new AdbDeviceInfo { Serial = "A1", State = AdbDeviceState.Device, Manufacturer = "Google", Model = "Pixel" }, // duplicate
            new AdbDeviceInfo { Serial = "B2", State = AdbDeviceState.Recovery }
        ], true));

        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(deviceMgr, adb, new MockFastbootService(), logger);

        await monitor.RefreshAsync();
        Assert.Equal(2, monitor.Devices.Count);
        Assert.Contains(monitor.Devices, d => d.SerialNumber == "A1" && d.ConnectionMode == UnifiedConnectionMode.Adb);
        Assert.Contains(monitor.Devices, d => d.SerialNumber == "B2" && d.ConnectionMode == UnifiedConnectionMode.Recovery);

        // Remove B2 -> stale cleanup
        adb.EnumerateHandler = _ => Task.FromResult(new AdbOperationResult(true, "ok",
        [
            new AdbDeviceInfo { Serial = "A1", State = AdbDeviceState.Device, Manufacturer = "Google", Model = "Pixel" }
        ], true));
        await monitor.RefreshAsync();
        Assert.Single(monitor.Devices);
        Assert.Equal("A1", monitor.Devices[0].SerialNumber);
    }

    [Fact]
    public async Task MidRefreshDisconnect_AndConcurrentRefreshPrevention()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var adb = new MockAdbService();
        var gate = new TaskCompletionSource();
        var enteredCount = 0;
        var concurrentOverlap = false;

        adb.EnumerateHandler = async ct =>
        {
            if (Interlocked.Increment(ref enteredCount) > 1)
            {
                concurrentOverlap = true;
            }

            await gate.Task.WaitAsync(ct);
            Interlocked.Decrement(ref enteredCount);
            return new AdbOperationResult(true, "ok", Array.Empty<AdbDeviceInfo>(), true);
        };

        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(deviceMgr, adb, new MockFastbootService(), logger);

        var usb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\MID01",
            Name = "Android ADB",
            PnpClass = "AndroidUsbDeviceClass",
            VendorId = "18D1",
            ProductId = "4EE7"
        };
        detector.SimulateArrival(usb);

        var t1 = monitor.RefreshAsync();
        var t2 = monitor.RefreshAsync();

        // Disconnect USB mid-refresh before releasing gate
        detector.SimulateRemoval(usb.DeviceId);
        gate.SetResult();

        await Task.WhenAll(t1, t2);

        Assert.False(concurrentOverlap);
        Assert.Empty(monitor.Devices);
    }

    [Fact]
    public async Task Cancellation_Disposal_AndStableSelectionBehavior()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var adb = new MockAdbService();
        var fb = new MockFastbootService();
        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        var monitor = new UnifiedDeviceMonitorService(deviceMgr, adb, fb, logger, debounceDelay: TimeSpan.FromMilliseconds(20));

        using var mainVm = new MainViewModel(
            deviceMgr,
            adb,
            fb,
            new FakeSettingsService(),
            new FakeDispatcherService(),
            logger,
            unifiedMonitor: monitor);

        var d1 = new AdbDeviceInfo { Serial = "KEEP1", State = AdbDeviceState.Device, Manufacturer = "Xiaomi", Model = "Redmi" };
        var d2 = new AdbDeviceInfo { Serial = "DROP2", State = AdbDeviceState.Device, Manufacturer = "Google", Model = "Pixel" };

        adb.EnumerateHandler = _ => Task.FromResult(new AdbOperationResult(true, "ok", [d1, d2], true));
        await monitor.RefreshAsync();

        var keepEntry = mainVm.ConnectedDevices.First(d => d.SerialNumber == "KEEP1");
        mainVm.SelectedDevice = keepEntry;
        Assert.Equal("KEEP1", mainVm.SelectedDevice.SerialNumber);

        // Refresh with KEEP1 still present -> stays selected
        await monitor.RefreshAsync();
        Assert.NotNull(mainVm.SelectedDevice);
        Assert.Equal("KEEP1", mainVm.SelectedDevice.SerialNumber);

        // Disconnect all -> SelectedDevice becomes null
        adb.EnumerateHandler = _ => Task.FromResult(new AdbOperationResult(true, "ok", Array.Empty<AdbDeviceInfo>(), true));
        await monitor.RefreshAsync();
        Assert.Null(mainVm.SelectedDevice);

        // Cancellation test
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor.RefreshAsync(cts.Token));

        // Disposal test
        monitor.Dispose();
        Assert.Throws<ObjectDisposedException>(() => monitor.Start());
    }
}
