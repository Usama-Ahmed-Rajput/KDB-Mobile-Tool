using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class DeviceManagerAndViewModelTests : IDisposable
{
    private readonly string _tempLogDir = Path.Combine(Path.GetTempPath(), $"kdb-test-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempLogDir))
        {
            Directory.Delete(_tempLogDir, recursive: true);
        }
    }

    [Fact]
    public async Task DeviceManagerViewModel_HandlesEmptyState_WhenNoDevicesDetected()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        using var vm = new DeviceManagerViewModel(service, new FakeDispatcherService());

        await service.RefreshAsync();

        Assert.Empty(vm.Devices);
        Assert.False(vm.HasDevices);
        Assert.False(vm.HasError);
        Assert.True(vm.IsEmpty);
    }

    [Fact]
    public async Task DeviceManagerViewModel_HandlesDetectionError()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector
        {
            EnumerateHandler = (_, _) => throw new InvalidOperationException("WMI service unavailable")
        };
        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        using var vm = new DeviceManagerViewModel(service, new FakeDispatcherService());

        await service.RefreshAsync();

        Assert.True(vm.HasError);
        Assert.Contains("WMI service unavailable", vm.ErrorMessage);
        Assert.False(vm.IsEmpty);
        Assert.Empty(vm.Devices);
    }

    [Fact]
    public async Task UsbArrivalAndRemovalEvents_UpdateViewModelsAndConnectionStatus()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        using var mainVm = new MainViewModel(
            service,
            new StubAdbService(),
            new StubFastbootService(),
            new FakeSettingsService(),
            new FakeDispatcherService(),
            logger);

        await mainVm.InitializeAsync();
        Assert.False(mainVm.IsDeviceConnected);
        Assert.Equal("No USB Devices", mainVm.ConnectionStatusText);

        var device1 = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\SERIAL001",
            Name = "Android Composite ADB Interface",
            Manufacturer = "Google Inc.",
            HardwareId = @"USB\VID_18D1&PID_4EE7",
            VendorId = "18D1",
            ProductId = "4EE7"
        };

        var device2 = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05AC&PID_12A8\SERIAL002",
            Name = "Apple Mobile Device USB Driver",
            Manufacturer = "Apple Inc.",
            HardwareId = @"USB\VID_05AC&PID_12A8",
            VendorId = "05AC",
            ProductId = "12A8"
        };

        detector.SimulateArrival(device1);
        detector.SimulateArrival(device2);

        Assert.Equal(2, mainVm.DeviceManagerViewModel.Devices.Count);
        Assert.True(mainVm.IsDeviceConnected);
        Assert.Equal("2 USB Devices", mainVm.ConnectionStatusText);

        detector.SimulateRemoval(device1.DeviceId);

        Assert.Single(mainVm.DeviceManagerViewModel.Devices);
        Assert.Equal("1 USB Device", mainVm.ConnectionStatusText);
        Assert.Equal(device2.DeviceId, mainVm.DeviceManagerViewModel.Devices[0].DeviceId);
    }

    [Fact]
    public async Task DeviceRemovalDuringScan_DoesNotLeaveStaleDevice()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        var scanStarted = new TaskCompletionSource();
        var allowScanFinish = new TaskCompletionSource();

        var device = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_1234&PID_5678\INST1",
            Name = "Test USB Device"
        };

        detector.EnumerateHandler = async (_, ct) =>
        {
            scanStarted.SetResult();
            await allowScanFinish.Task.WaitAsync(ct);
            return [device];
        };

        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        var refreshTask = service.RefreshAsync();

        await scanStarted.Task;
        detector.SimulateRemoval(device.DeviceId);
        allowScanFinish.SetResult();

        await refreshTask;

        Assert.Empty(service.ConnectedDevices);
    }

    [Fact]
    public void NavigationCommand_SwitchesCurrentSectionAndViewModel()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        using var mainVm = new MainViewModel(
            service,
            new StubAdbService(),
            new StubFastbootService(),
            new FakeSettingsService(),
            new FakeDispatcherService(),
            logger);

        Assert.Equal(NavigationSection.Dashboard, mainVm.CurrentSection);
        Assert.IsType<DashboardViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.DeviceManager);
        Assert.Equal(NavigationSection.DeviceManager, mainVm.CurrentSection);
        Assert.IsType<DeviceManagerViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.Logs);
        Assert.Equal(NavigationSection.Logs, mainVm.CurrentSection);
        Assert.IsType<LogsViewModel>(mainVm.CurrentViewModel);

        mainVm.OpenSettingsCommand.Execute(null);
        Assert.Equal(NavigationSection.Settings, mainVm.CurrentSection);
        Assert.IsType<SettingsViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.About);
        Assert.Equal(NavigationSection.About, mainVm.CurrentSection);
        Assert.IsType<AboutViewModel>(mainVm.CurrentViewModel);
    }

    [Fact]
    public void FileAppLogger_WritesEntriesToMemoryAndDisk()
    {
        var logger = new FileAppLogger(_tempLogDir);
        logger.LogInfo("Test", "Startup verified");
        logger.LogWarning("USB", "Transient warning");
        logger.LogError("USB", "Sample error", new TimeoutException("Timed out"));

        var entries = logger.GetRecentEntries(10);
        Assert.Equal(3, entries.Count);
        Assert.Equal(LogLevel.Error, entries[0].Level);
        Assert.Contains("TimeoutException", entries[0].ExceptionSummary);
        Assert.True(File.Exists(logger.CurrentLogFilePath));

        var fileContent = File.ReadAllText(logger.CurrentLogFilePath);
        Assert.Contains("Startup verified", fileContent);
        Assert.Contains("Sample error", fileContent);
    }

    [Fact]
    public void UsbIdParser_ExtractsVidPidAndNormalizesUnknown()
    {
        var (vid, pid) = UsbIdParser.ExtractVidPid(@"USB\VID_04E8&PID_6860\R58N12345");
        Assert.Equal("04E8", vid);
        Assert.Equal("6860", pid);

        var (missingVid, missingPid) = UsbIdParser.ExtractVidPid("ROOT_HUB30");
        Assert.Null(missingVid);
        Assert.Null(missingPid);

        Assert.Equal("Unknown", UsbIdParser.NormalizeOrUnknown(null));
        Assert.Equal("Unknown", UsbIdParser.NormalizeOrUnknown("   "));
        Assert.Equal("Samsung", UsbIdParser.NormalizeOrUnknown(" Samsung "));
    }

    [Fact]
    public void DuplicateArrivalEvents_DoNotDuplicateConnectedDeviceRecord()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);
        service.StartMonitoring();

        var device = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\DUP01",
            Name = "Composite USB Device"
        };

        detector.SimulateArrival(device);
        detector.SimulateArrival(device);

        Assert.Single(service.ConnectedDevices);
    }

    [Fact]
    public async Task Dispose_StopsMonitoringAndProtocolStubsReportPhase2Standby()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        var service = new DeviceManagerService(detector, new FakeSettingsService(), logger);

        service.StartMonitoring();
        Assert.True(detector.IsMonitoring);

        service.Dispose();
        Assert.False(detector.IsMonitoring);

        var adb = await new StubAdbService().GetStatusAsync();
        var fastboot = await new StubFastbootService().GetStatusAsync();

        Assert.False(adb.IsConfigured);
        Assert.Contains("Phase 2", adb.State);
        Assert.False(fastboot.IsConfigured);
        Assert.Contains("Phase 2", fastboot.State);
    }
}
