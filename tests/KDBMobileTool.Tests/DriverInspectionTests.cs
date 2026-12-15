using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Infrastructure.Usb;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class DriverInspectionTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-driver-test-{Guid.NewGuid():N}");

    public DriverInspectionTests()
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

    private sealed class MockWmiProvider : IRawWmiDriverProvider
    {
        private readonly Func<CancellationToken, Task<(IReadOnlyList<RawPnpDeviceRecord>, IReadOnlyList<RawSignedDriverRecord>)>> _handler;

        public MockWmiProvider(
            Func<CancellationToken, Task<(IReadOnlyList<RawPnpDeviceRecord>, IReadOnlyList<RawSignedDriverRecord>)>> handler)
        {
            _handler = handler;
        }

        public Task<(IReadOnlyList<RawPnpDeviceRecord> PnpDevices, IReadOnlyList<RawSignedDriverRecord> SignedDrivers)> QueryAsync(
            CancellationToken cancellationToken) => _handler(cancellationToken);
    }

    [Fact]
    public async Task InspectDriversAsync_DetectsHealthyAndSignedDriverMetadata()
    {
        var provider = new MockWmiProvider(_ => Task.FromResult((
            (IReadOnlyList<RawPnpDeviceRecord>)
            [
                new RawPnpDeviceRecord(
                    @"USB\VID_18D1&PID_4EE7\SER01",
                    "Android Composite ADB Interface",
                    "Android Composite ADB Interface",
                    "Google Inc.",
                    @"USB\VID_18D1&PID_4EE7",
                    [],
                    "AndroidUsbDeviceClass",
                    "android_winusb",
                    0,
                    "OK")
            ],
            (IReadOnlyList<RawSignedDriverRecord>)
            [
                new RawSignedDriverRecord(
                    @"USB\VID_18D1&PID_4EE7\SER01",
                    "Google, Inc.",
                    "11.0.0.0",
                    "20230815000000.000000+000",
                    "android_winusb.inf",
                    true,
                    "Google LLC")
            ])));

        var service = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), provider);
        var result = await service.InspectDriversAsync();

        Assert.True(result.Success);
        Assert.Equal(1, result.TotalDevices);
        Assert.Equal(1, result.HealthyCount);
        Assert.Equal(0, result.MissingCount);
        Assert.Equal(0, result.ProblematicCount);

        var d = Assert.Single(result.Drivers);
        Assert.Equal("Google", d.OemCategory);
        Assert.Equal(DriverHealthStatus.Healthy, d.Status.Health);
        Assert.Equal("Google, Inc.", d.DriverProvider);
        Assert.Equal("11.0.0.0", d.DriverVersion);
        Assert.Equal("2023-08-15", d.DriverDate);
        Assert.Equal("android_winusb.inf", d.InfName);
        Assert.True(d.IsSigned);
        Assert.Contains("Google LLC", d.DigitalSignatureDisplay);
        Assert.Null(d.Guidance);
    }

    [Theory]
    [InlineData(28u, DriverHealthStatus.MissingDriver, "Missing Driver (Code 28)")]
    [InlineData(10u, DriverHealthStatus.DriverError, "Cannot Start (Code 10)")]
    [InlineData(31u, DriverHealthStatus.DriverError, "Not Working Properly (Code 31)")]
    [InlineData(39u, DriverHealthStatus.DriverError, "Driver Corrupted (Code 39)")]
    [InlineData(22u, DriverHealthStatus.Disabled, "Disabled (Code 22)")]
    public async Task InspectDriversAsync_MapsPnpErrorCodesAndGeneratesGuidance(
        uint errorCode,
        DriverHealthStatus expectedHealth,
        string expectedText)
    {
        var provider = new MockWmiProvider(_ => Task.FromResult((
            (IReadOnlyList<RawPnpDeviceRecord>)
            [
                new RawPnpDeviceRecord(
                    @"USB\VID_04E8&PID_6860\SAMS01",
                    "SAMSUNG_Android",
                    "SAMSUNG_Android",
                    "Samsung",
                    @"USB\VID_04E8&PID_6860",
                    [],
                    "Unknown",
                    null,
                    errorCode,
                    "Error")
            ],
            (IReadOnlyList<RawSignedDriverRecord>)Array.Empty<RawSignedDriverRecord>())));

        var service = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), provider);
        var result = await service.InspectDriversAsync();

        var d = Assert.Single(result.Drivers);
        Assert.Equal("Samsung", d.OemCategory);
        Assert.Equal(expectedHealth, d.Status.Health);
        Assert.Equal(errorCode, d.Status.PnpErrorCode);
        Assert.Equal(expectedText, d.Status.StatusText);
        Assert.NotNull(d.Guidance);
        Assert.Equal("Samsung", d.Guidance.OemName);
    }

    [Fact]
    public async Task InspectDriversAsync_ExcludesUnknownUsbByDefault_AndIncludesWhenRequested()
    {
        var provider = new MockWmiProvider(_ => Task.FromResult((
            (IReadOnlyList<RawPnpDeviceRecord>)
            [
                new RawPnpDeviceRecord(
                    @"USB\VID_ABCD&PID_9999\UNK01",
                    "Unknown USB Composite",
                    "Unknown USB Composite",
                    "Unknown",
                    @"USB\VID_ABCD&PID_9999",
                    [],
                    "USB",
                    "usbccgp",
                    0,
                    "OK")
            ],
            (IReadOnlyList<RawSignedDriverRecord>)Array.Empty<RawSignedDriverRecord>())));

        var service = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), provider);

        var defaultRes = await service.InspectDriversAsync(includeAllUsb: false);
        Assert.Empty(defaultRes.Drivers);

        var allRes = await service.InspectDriversAsync(includeAllUsb: true);
        Assert.Single(allRes.Drivers);
    }

    [Theory]
    [InlineData("04E8", "SAMSUNG Mobile", "Samsung")]
    [InlineData("2717", "Xiaomi MTP", "Xiaomi")]
    [InlineData("12D1", "Huawei Mobile", "Huawei")]
    [InlineData("22D9", "OPPO Mobile", "OPPO")]
    [InlineData("2D95", "Vivo Mobile", "Vivo")]
    [InlineData("22B8", "Motorola ADB", "Motorola")]
    [InlineData("0421", "Nokia USB", "Nokia")]
    [InlineData("17EF", "Lenovo ADB", "Lenovo")]
    [InlineData("0E8D", "Tecno Preloader", "Tecno")]
    [InlineData("0E8D", "Infinix Preloader", "Infinix")]
    [InlineData("05AC", "Apple Mobile Device", "Apple")]
    [InlineData("18D1", "Android ADB", "Google")]
    [InlineData("2A70", "OnePlus ADB", "Universal Android")]
    public void IdentifyOem_RecognizesAllMobileOemsFromVerifiedVids(string vid, string name, string expectedOem)
    {
        var usb = new UsbDeviceInfo
        {
            DeviceId = $@"USB\VID_{vid}&PID_1234\001",
            Name = name,
            VendorId = vid,
            ProductId = "1234"
        };

        Assert.Equal(expectedOem, DriverInspectionAnalyzer.IdentifyOem(vid, usb));
    }

    [Fact]
    public async Task InspectDriversAsync_HandlesWmiException_Cancellation_AndMultipleDevices()
    {
        var errorProvider = new MockWmiProvider(_ => throw new InvalidOperationException("WMI quota exceeded"));
        var errService = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), errorProvider);
        var errResult = await errService.InspectDriversAsync();
        Assert.False(errResult.Success);
        Assert.Contains("WMI quota exceeded", errResult.Message);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelProvider = new MockWmiProvider(ct =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(((IReadOnlyList<RawPnpDeviceRecord>)[], (IReadOnlyList<RawSignedDriverRecord>)[]));
        });
        var cancelService = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), cancelProvider);
        await Assert.ThrowsAsync<OperationCanceledException>(() => cancelService.InspectDriversAsync(cancellationToken: cts.Token));

        // Multiple devices
        var multiProvider = new MockWmiProvider(_ => Task.FromResult((
            (IReadOnlyList<RawPnpDeviceRecord>)
            [
                new RawPnpDeviceRecord(@"USB\VID_05AC&PID_12A8\AP1", "Apple Mobile Device USB Driver", null, "Apple Inc.", @"USB\VID_05AC&PID_12A8", [], "USB", "USBAAPL64", 0, "OK"),
                new RawPnpDeviceRecord(@"USB\VID_2717&PID_FF40\XM1", "Xiaomi Redmi MTP", null, "Xiaomi", @"USB\VID_2717&PID_FF40", [], "WPD", "WUDFRd", 28, "Error")
            ],
            (IReadOnlyList<RawSignedDriverRecord>)Array.Empty<RawSignedDriverRecord>())));
        var multiService = new WindowsDriverInspectionService(new MobileDeviceClassifier(), new FileAppLogger(_tempDir), multiProvider);
        var multiResult = await multiService.InspectDriversAsync();
        Assert.Equal(2, multiResult.TotalDevices);
        Assert.Equal(1, multiResult.HealthyCount);
        Assert.Equal(1, multiResult.MissingCount);
    }

    [Fact]
    public async Task UnifiedDeviceMonitor_IntegratesDriverHealth_WithoutDuplicatingRecords()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);

        var usb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_04E8&PID_6860\UNIF01",
            Name = "SAMSUNG Mobile USB",
            Manufacturer = "Samsung",
            Service = "dg_ssudbus",
            VendorId = "04E8",
            ProductId = "6860"
        };
        detector.SimulateArrival(usb);

        var driverProvider = new MockWmiProvider(_ => Task.FromResult((
            (IReadOnlyList<RawPnpDeviceRecord>)
            [
                new RawPnpDeviceRecord(usb.DeviceId, usb.Name, usb.Name, "Samsung", @"USB\VID_04E8&PID_6860", [], "USB", "dg_ssudbus", 28, "Error")
            ],
            (IReadOnlyList<RawSignedDriverRecord>)Array.Empty<RawSignedDriverRecord>())));
        var driverService = new WindowsDriverInspectionService(new MobileDeviceClassifier(), logger, driverProvider);

        using var monitor = new UnifiedDeviceMonitorService(
            deviceMgr,
            new FakeAdbService(),
            new StubFastbootService(),
            logger,
            driverInspectionService: driverService);

        await monitor.RefreshAsync();

        var item = Assert.Single(monitor.Devices);
        Assert.NotNull(item.DriverInfo);
        Assert.Equal("Missing Driver (Code 28)", item.DriverHealthDisplay);

        var vm = new DriversViewModel(driverService, new FakeDispatcherService());
        await vm.ScanDriversCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.TotalDevices);
        Assert.Equal(1, vm.MissingCount);
        Assert.True(vm.HasGuidance);
    }
}
