using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class Phase3Milestone1Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p31-test-{Guid.NewGuid():N}");

    public Phase3Milestone1Tests()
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

    [Fact]
    public void SerialPortAnalyzer_ExtractsPortName_AndCategorizesMobilePorts()
    {
        Assert.Equal("COM14", SerialPortAnalyzer.ExtractPortName("Qualcomm HS-USB QDLoader 9008 (COM14)"));
        Assert.Null(SerialPortAnalyzer.ExtractPortName("Standard USB Device"));

        Assert.Equal(
            SerialPortCategory.QualcommEdl,
            SerialPortAnalyzer.CategorizePort("Qualcomm HS-USB QDLoader 9008", "Qualcomm", "05C6", "9008"));
        Assert.Equal(
            SerialPortCategory.MediaTekPreloader,
            SerialPortAnalyzer.CategorizePort("MediaTek PreLoader USB VCOM Port", "MediaTek", "0E8D", "2000"));
        Assert.Equal(
            SerialPortCategory.SamsungModem,
            SerialPortAnalyzer.CategorizePort("SAMSUNG Mobile USB Modem", "Samsung", "04E8", "685D"));
        Assert.Equal(
            SerialPortCategory.Unknown,
            SerialPortAnalyzer.CategorizePort("USB Serial Port", "FTDI", "0403", "6001"));
    }

    [Fact]
    public async Task UnifiedMonitor_DetectsQualcommEdl_MediaTekBrom_AndSamsungDownloadMode_WithComPortCorrelation()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var portDetector = new FakeSerialPortDetector();
        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(
            deviceMgr,
            new FakeAdbService(),
            new StubFastbootService(),
            logger,
            serialPortDetector: portDetector);

        var qcomUsb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05C6&PID_9008\5&1234&0&1",
            Name = "Qualcomm HS-USB QDLoader 9008",
            Manufacturer = "Qualcomm",
            VendorId = "05C6",
            ProductId = "9008"
        };
        var mtkUsb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_0E8D&PID_2000\5&5678&0&2",
            Name = "MediaTek PreLoader USB VCOM",
            Manufacturer = "MediaTek",
            VendorId = "0E8D",
            ProductId = "2000"
        };
        var samUsb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_04E8&PID_685D\5&9999&0&3",
            Name = "SAMSUNG Mobile USB Modem",
            Manufacturer = "Samsung",
            VendorId = "04E8",
            ProductId = "685D"
        };

        portDetector.Ports =
        [
            new SerialPortInfo
            {
                PortName = "COM7",
                Description = "Qualcomm HS-USB QDLoader 9008",
                PnpDeviceId = qcomUsb.DeviceId,
                Manufacturer = "Qualcomm",
                VendorId = "05C6",
                ProductId = "9008",
                Category = SerialPortCategory.QualcommEdl
            },
            new SerialPortInfo
            {
                PortName = "COM9",
                Description = "MediaTek PreLoader USB VCOM",
                PnpDeviceId = mtkUsb.DeviceId,
                Manufacturer = "MediaTek",
                VendorId = "0E8D",
                ProductId = "2000",
                Category = SerialPortCategory.MediaTekPreloader
            },
            new SerialPortInfo
            {
                PortName = "COM12",
                Description = "SAMSUNG Mobile USB Modem",
                PnpDeviceId = samUsb.DeviceId,
                Manufacturer = "Samsung",
                VendorId = "04E8",
                ProductId = "685D",
                Category = SerialPortCategory.SamsungModem
            }
        ];

        detector.SimulateArrival(qcomUsb);
        detector.SimulateArrival(mtkUsb);
        detector.SimulateArrival(samUsb);
        await monitor.RefreshAsync();

        Assert.Equal(3, monitor.Devices.Count);

        var qcom = Assert.Single(monitor.Devices, d => d.ConnectionMode == UnifiedConnectionMode.QualcommEdl);
        Assert.Equal("Qualcomm", qcom.ChipsetInfo.Vendor);
        Assert.Equal("COM7", qcom.ChipsetInfo.SerialPortName);

        var mtk = Assert.Single(monitor.Devices, d => d.ConnectionMode == UnifiedConnectionMode.MediaTekBrom);
        Assert.Equal("MediaTek", mtk.ChipsetInfo.Vendor);
        Assert.Equal("COM9", mtk.ChipsetInfo.SerialPortName);

        var sam = Assert.Single(monitor.Devices, d => d.ConnectionMode == UnifiedConnectionMode.SamsungDownloadMode);
        Assert.Equal("COM12", sam.ChipsetInfo.SerialPortName);
    }

    [Fact]
    public async Task AdbService_ReadsChipsetProperties_AndSynthesizesChipsetInfo()
    {
        var logger = new FileAppLogger(_tempDir);
        var fakeAdbExe = Path.Combine(_tempDir, "adb.exe");
        await File.WriteAllTextAsync(fakeAdbExe, string.Empty);

        var settings = new FakeSettingsService();
        settings.Current.AdbExecutablePath = fakeAdbExe;

        var runner = new FakeAdbProcessRunner(new Dictionary<string, string>
        {
            ["devices -l"] = "List of devices attached\nABC12345               device product:sunfish model:Pixel_4a device:sunfish\n",
            ["-s ABC12345 get-serialno"] = "ABC12345\n",
            ["-s ABC12345 shell getprop ro.product.manufacturer"] = "Google\n",
            ["-s ABC12345 shell getprop ro.product.model"] = "Pixel 4a\n",
            ["-s ABC12345 shell getprop ro.product.device"] = "sunfish\n",
            ["-s ABC12345 shell getprop ro.build.version.release"] = "13\n",
            ["-s ABC12345 shell getprop ro.build.version.sdk"] = "33\n",
            ["-s ABC12345 shell getprop ro.board.platform"] = "sm6150\n",
            ["-s ABC12345 shell getprop ro.hardware"] = "sunfish\n",
            ["-s ABC12345 shell getprop ro.boot.hardware"] = "qcom\n"
        });

        var adb = new AdbService(new PlatformToolsLocator(settings), runner, logger);
        var result = await adb.EnumerateDevicesAsync(fetchProperties: true);

        Assert.True(result.Success);
        var dev = Assert.Single(result.Devices);
        Assert.Equal("sm6150", dev.BoardPlatform);
        Assert.Equal("sunfish", dev.Hardware);
        Assert.Equal("qcom", dev.BootHardware);

        var chipset = SerialPortAnalyzer.BuildChipsetInfo(null, dev, null, null, UnifiedConnectionMode.Adb);
        Assert.Equal("Qualcomm", chipset.Vendor);
        Assert.Equal("sm6150", chipset.Platform);
        Assert.Equal("sunfish", chipset.Board);
        Assert.Equal("ADB", chipset.Source);
    }

    [Fact]
    public void DiagnosticReportService_HandlesNullDevice_FormatsJsonAndMarkdown_AndRedactsSensitivePatterns()
    {
        var reportService = new DiagnosticReportService(new FakeSettingsService());

        var emptyReport = reportService.BuildReport(null);
        Assert.Equal("No Device Connected", emptyReport.DeviceIdentity);
        Assert.NotEmpty(emptyReport.UnavailableFields);
        Assert.NotEmpty(emptyReport.Warnings);

        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:XYZ987",
            Manufacturer = "Xiaomi",
            Model = "Redmi Note 12",
            SerialNumber = "XYZ987",
            ConnectionMode = UnifiedConnectionMode.AdbUnauthorized,
            ChipsetInfo = new DeviceChipsetInfo
            {
                Vendor = "Qualcomm",
                Platform = "bengal",
                Board = "tapas",
                SerialPortName = "None",
                Source = "ADB"
            },
            SerialPortInfo = new SerialPortInfo
            {
                PortName = "COM4",
                Description = "Diag Port",
                Category = SerialPortCategory.QualcommEdl
            }
        };

        var report = reportService.BuildReport(
            device,
            extraWarnings: ["Auth header token=super-secret-12345 password=my-pass"]);

        var json = reportService.FormatAsJson(report);
        var md = reportService.FormatAsMarkdown(report);

        Assert.Contains("\"Manufacturer\": \"Xiaomi\"", json);
        Assert.Contains("\"Platform\": \"bengal\"", json);
        Assert.DoesNotContain("super-secret-12345", json);
        Assert.DoesNotContain("my-pass", json);
        Assert.Contains("[REDACTED]", json);

        Assert.Contains("# KDB MOBILE TOOL — Device Diagnostic Report", md);
        Assert.Contains("Redmi Note 12", md);
        Assert.Contains("**COM4**", md);
        Assert.DoesNotContain("super-secret-12345", md);
    }

    [Fact]
    public async Task UnifiedMonitor_PropagatesSerialPortCancellation_AndHandlesErrorsGracefully()
    {
        var logger = new FileAppLogger(_tempDir);
        var detector = new FakeUsbDeviceDetector();
        var portDetector = new ThrowingSerialPortDetector { ThrowCancellation = false };
        using var deviceMgr = new DeviceManagerService(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);
        using var monitor = new UnifiedDeviceMonitorService(
            deviceMgr,
            new FakeAdbService(),
            new StubFastbootService(),
            logger,
            serialPortDetector: portDetector);

        detector.SimulateArrival(new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05C6&PID_9008\1",
            Name = "Qualcomm HS-USB QDLoader 9008",
            VendorId = "05C6",
            ProductId = "9008"
        });

        await monitor.RefreshAsync();
        Assert.NotNull(monitor.LastError);

        portDetector.ThrowCancellation = true;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor.RefreshAsync());
    }

    private sealed class FakeSerialPortDetector : ISerialPortDetector
    {
        public IReadOnlyList<SerialPortInfo> Ports { get; set; } = Array.Empty<SerialPortInfo>();

        public Task<IReadOnlyList<SerialPortInfo>> EnumeratePortsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Ports);
    }

    private sealed class ThrowingSerialPortDetector : ISerialPortDetector
    {
        public bool ThrowCancellation { get; set; }

        public Task<IReadOnlyList<SerialPortInfo>> EnumeratePortsAsync(CancellationToken cancellationToken = default)
        {
            if (ThrowCancellation)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            throw new InvalidOperationException("Simulated COM enumeration failure");
        }
    }

    private sealed class StubFastbootService : IFastbootService
    {
        public PlatformToolLocation LocateExecutable() => new(false, null, "Not configured");
        public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtocolStatusInfo("Fastboot", "Not Installed", "Stub", false));
        public Task<FastbootVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new FastbootVersionInfo(false, null, "Stub", "Unavailable"));
        public Task<FastbootOperationResult> EnumerateDevicesAsync(bool fetchDetails = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(new FastbootOperationResult(false, "Not installed", Array.Empty<FastbootDeviceInfo>()));
        public Task<FastbootDeviceInfo?> ReadDeviceInfoAsync(string serial, CancellationToken cancellationToken = default) =>
            Task.FromResult<FastbootDeviceInfo?>(null);
    }

    private sealed class FakeAdbProcessRunner : IProcessRunner
    {
        private readonly Dictionary<string, string> _responses;

        public FakeAdbProcessRunner(Dictionary<string, string> responses)
        {
            _responses = responses;
        }

        public Task<ProcessExecutionResult> ExecuteAsync(ProcessExecutionOptions options, CancellationToken cancellationToken = default)
        {
            var key = string.Join(" ", options.Arguments);
            var stdout = _responses.TryGetValue(key, out var val) ? val : string.Empty;
            return Task.FromResult(new ProcessExecutionResult(0, stdout, string.Empty, TimeSpan.FromMilliseconds(5)));
        }
    }
}
