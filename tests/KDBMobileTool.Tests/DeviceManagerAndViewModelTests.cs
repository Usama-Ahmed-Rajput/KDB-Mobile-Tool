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

    private static DeviceManagerService CreateService(FakeUsbDeviceDetector detector, FileAppLogger logger) =>
        new(detector, new MobileDeviceClassifier(), new FakeSettingsService(), logger);

    [Fact]
    public async Task DeviceManagerViewModel_HandlesEmptyState_WhenNoMobileDeviceConnected()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = CreateService(detector, logger);
        using var vm = new DeviceManagerViewModel(service, new FakeDispatcherService());
        using var dashboard = new DashboardViewModel(
            service,
            new FakeAdbService(),
            new StubFastbootService(),
            logger,
            new FakeDispatcherService(),
            _ => { });

        await service.RefreshAsync();

        Assert.Empty(vm.Devices);
        Assert.False(vm.HasDevices);
        Assert.False(vm.HasError);
        Assert.True(vm.IsEmpty);
        Assert.Equal("No Mobile Device Connected", dashboard.UsbConnectionStatus);
        Assert.Equal(0, dashboard.ConnectedDeviceCount);
    }

    [Fact]
    public async Task NonMobileHardware_IsExcludedFromDefaultMobileList_EvenWhenPresent()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector
        {
            EnumerateHandler = (_, _) => Task.FromResult<IReadOnlyList<UsbDeviceInfo>>(
            [
                new UsbDeviceInfo
                {
                    DeviceId = @"USB\VID_046D&PID_C077\MOUSE01",
                    Name = "USB Optical Mouse",
                    PnpClass = "Mouse",
                    Service = "mouhid"
                },
                new UsbDeviceInfo
                {
                    DeviceId = @"USB\VID_04F2&PID_B6D9\CAM01",
                    Name = "Integrated Camera",
                    PnpClass = "Camera",
                    Service = "usbvideo"
                },
                new UsbDeviceInfo
                {
                    DeviceId = @"USB\VID_8087&PID_0029\BT01",
                    Name = "Intel(R) Wireless Bluetooth(R)",
                    PnpClass = "Bluetooth",
                    Service = "BTHUSB"
                },
                new UsbDeviceInfo
                {
                    DeviceId = @"USB\ROOT_HUB30\4&1A2B3C&0",
                    Name = "USB Root Hub (USB 3.0)",
                    PnpClass = "USB",
                    Service = "usbhub3"
                }
            ])
        };

        using var service = CreateService(detector, logger);
        using var vm = new DeviceManagerViewModel(service, new FakeDispatcherService());

        await service.RefreshAsync();

        Assert.Empty(service.ConnectedDevices);
        Assert.Empty(vm.Devices);
        Assert.True(vm.IsEmpty);
        Assert.Equal(4, service.AllUsbDevices.Count);

        vm.ShowAllUsbHardware = true;
        Assert.Equal(4, vm.Devices.Count);
    }

    [Fact]
    public async Task DeviceManagerViewModel_HandlesDetectionError()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector
        {
            EnumerateHandler = (_, _) => throw new InvalidOperationException("WMI service unavailable")
        };
        using var service = CreateService(detector, logger);
        using var vm = new DeviceManagerViewModel(service, new FakeDispatcherService());

        await service.RefreshAsync();

        Assert.True(vm.HasError);
        Assert.Contains("WMI service unavailable", vm.ErrorMessage);
        Assert.False(vm.IsEmpty);
        Assert.Empty(vm.Devices);
    }

    [Fact]
    public async Task UsbArrivalAndRemovalEvents_UpdateViewModelsForMultipleMobileDevices()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = CreateService(detector, logger);
        using var monitor = new UnifiedDeviceMonitorService(
            service,
            new FakeAdbService(),
            new StubFastbootService(),
            logger,
            debounceDelay: TimeSpan.FromMilliseconds(15));
        using var mainVm = new MainViewModel(
            service,
            new FakeAdbService(),
            new StubFastbootService(),
            new FakeSettingsService(),
            new FakeDispatcherService(),
            logger,
            unifiedMonitor: monitor);

        await mainVm.InitializeAsync();
        Assert.False(mainVm.IsDeviceConnected);
        Assert.Equal("No Mobile Device", mainVm.ConnectionStatusText);

        var androidDevice = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\SERIAL001",
            Name = "Android Composite ADB Interface",
            Manufacturer = "Google Inc.",
            HardwareId = @"USB\VID_18D1&PID_4EE7",
            PnpClass = "AndroidUsbDeviceClass",
            VendorId = "18D1",
            ProductId = "4EE7"
        };

        var appleDevice = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05AC&PID_12A8\SERIAL002",
            Name = "Apple Mobile Device USB Driver",
            Manufacturer = "Apple Inc.",
            HardwareId = @"USB\VID_05AC&PID_12A8",
            VendorId = "05AC",
            ProductId = "12A8"
        };

        detector.SimulateArrival(androidDevice);
        detector.SimulateArrival(appleDevice);
        await monitor.RefreshAsync();

        Assert.Equal(2, mainVm.DeviceManagerViewModel.Devices.Count);
        Assert.True(mainVm.IsDeviceConnected);
        Assert.Equal("2 Mobile Devices", mainVm.ConnectionStatusText);

        detector.SimulateRemoval(androidDevice.DeviceId);
        await monitor.RefreshAsync();

        Assert.Single(mainVm.DeviceManagerViewModel.Devices);
        Assert.Equal("1 Mobile Device", mainVm.ConnectionStatusText);
        Assert.Equal(appleDevice.DeviceId, mainVm.DeviceManagerViewModel.Devices[0].DeviceId);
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
            DeviceId = @"USB\VID_18D1&PID_4EE7\INST1",
            Name = "Android ADB Interface",
            PnpClass = "AndroidUsbDeviceClass",
            VendorId = "18D1",
            ProductId = "4EE7"
        };

        detector.EnumerateHandler = async (_, ct) =>
        {
            scanStarted.SetResult();
            await allowScanFinish.Task.WaitAsync(ct);
            return [device];
        };

        using var service = CreateService(detector, logger);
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
        using var service = CreateService(detector, logger);
        using var mainVm = new MainViewModel(
            service,
            new FakeAdbService(),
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

        mainVm.NavigateCommand.Execute(NavigationSection.Adb);
        Assert.Equal(NavigationSection.Adb, mainVm.CurrentSection);
        Assert.IsType<AdbWorkspaceViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.Fastboot);
        Assert.Equal(NavigationSection.Fastboot, mainVm.CurrentSection);
        Assert.IsType<FastbootWorkspaceViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.Configuration);
        Assert.Equal(NavigationSection.Configuration, mainVm.CurrentSection);
        Assert.IsType<ConfigurationViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.Drivers);
        Assert.Equal(NavigationSection.Drivers, mainVm.CurrentSection);
        Assert.IsType<DriversViewModel>(mainVm.CurrentViewModel);

        mainVm.NavigateCommand.Execute(NavigationSection.About);
        Assert.Equal(NavigationSection.About, mainVm.CurrentSection);
        Assert.IsType<AboutViewModel>(mainVm.CurrentViewModel);
        Assert.Equal("Usama Ahmed Rajput", mainVm.AboutViewModel.OwnerName);
    }

    [Fact]
    public void BrandToolbar_ContainsAll13Brands_AndNavigatesToFuturePhaseWorkspace()
    {
        var logger = new FileAppLogger(_tempLogDir);
        var detector = new FakeUsbDeviceDetector();
        using var service = CreateService(detector, logger);
        using var mainVm = new MainViewModel(
            service,
            new FakeAdbService(),
            new StubFastbootService(),
            new FakeSettingsService(),
            new FakeDispatcherService(),
            logger);

        Assert.Equal(13, mainVm.Brands.Count);
        Assert.Contains(mainVm.Brands, b => b.DisplayName == "Xiaomi");
        Assert.Contains(mainVm.Brands, b => b.DisplayName == "Samsung");
        Assert.Contains(mainVm.Brands, b => b.DisplayName == "Apple");
        Assert.Contains(mainVm.Brands, b => b.DisplayName == "Universal");

        var samsung = mainVm.Brands.First(b => b.DisplayName == "Samsung");
        mainVm.SelectBrandCommand.Execute(samsung);

        Assert.Equal(NavigationSection.BrandWorkspace, mainVm.CurrentSection);
        Assert.Equal("Samsung", mainVm.SelectedBrand.DisplayName);
        Assert.Equal("SM", mainVm.SelectedBrand.ShortCode);
        Assert.Contains("Unavailable", mainVm.ActiveModuleStatus);
        var brandVm = Assert.IsType<BrandWorkspaceViewModel>(mainVm.CurrentViewModel);
        Assert.False(brandVm.IsServicingEnabled);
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
        using var service = CreateService(detector, logger);
        service.StartMonitoring();

        var device = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\DUP01",
            Name = "Android Composite ADB Interface",
            PnpClass = "AndroidUsbDeviceClass",
            VendorId = "18D1",
            ProductId = "4EE7"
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
        var service = CreateService(detector, logger);

        service.StartMonitoring();
        Assert.True(detector.IsMonitoring);

        service.Dispose();
        Assert.False(detector.IsMonitoring);

        var adb = await new FakeAdbService().GetStatusAsync();
        var fastboot = await new StubFastbootService().GetStatusAsync();

        Assert.False(adb.IsConfigured);
        Assert.False(fastboot.IsConfigured);
        Assert.Contains("Phase 2", fastboot.State);
    }

    [Fact]
    public void WindowStateCoordinator_HandlesMinimizeMaximizeRestoreAndClose()
    {
        var host = new FakeAppWindowHost();
        var coordinator = new WindowStateCoordinator(host);

        coordinator.ToggleMaximizeRestore();
        Assert.Equal(AppWindowState.Maximized, host.CurrentState);

        coordinator.ToggleMaximizeRestore();
        Assert.Equal(AppWindowState.Normal, host.CurrentState);

        coordinator.Minimize();
        Assert.Equal(AppWindowState.Minimized, host.CurrentState);

        coordinator.Close();
        Assert.True(host.IsClosed);
    }

    private sealed class FakeAppWindowHost : IAppWindowHost
    {
        public AppWindowState CurrentState { get; set; } = AppWindowState.Normal;
        public bool IsClosed { get; private set; }
        public void CloseWindow() => IsClosed = true;
    }
}
