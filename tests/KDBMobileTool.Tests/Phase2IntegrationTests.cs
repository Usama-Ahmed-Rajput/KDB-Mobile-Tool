using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.Tests;

public sealed class Phase2IntegrationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p27-test-{Guid.NewGuid():N}");

    public Phase2IntegrationTests()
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

    private ServiceProvider BuildFullProvider(FakeUsbDeviceDetector usbDetector, IProcessRunner? processRunner = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger(_tempDir));
        services.AddSingleton<ISettingsService, FakeSettingsService>();
        services.AddSingleton<IProcessRunner>(processRunner ?? new StubProcessRunner());
        services.AddSingleton<IDispatcherService, FakeDispatcherService>();
        services.AddSingleton<IPlatformToolsLocator, PlatformToolsLocator>();
        services.AddSingleton<IUsbDeviceDetector>(usbDetector);
        services.AddSingleton<IMobileDeviceClassifier, MobileDeviceClassifier>();
        services.AddSingleton<IDriverInspectionService, StubDriverInspectionService>();
        services.AddSingleton<IDeviceManagerService, DeviceManagerService>();
        services.AddSingleton<IAdbService, AdbService>();
        services.AddSingleton<IFastbootService, FastbootService>();
        services.AddSingleton<IUnifiedDeviceMonitorService, UnifiedDeviceMonitorService>();

        services.AddSingleton<IManufacturerModule, XiaomiManufacturerModule>();
        services.AddSingleton<IManufacturerModule, SamsungManufacturerModule>();
        services.AddSingleton<IManufacturerModule, HuaweiManufacturerModule>();
        services.AddSingleton<IManufacturerModule, OppoManufacturerModule>();
        services.AddSingleton<IManufacturerModule, VivoManufacturerModule>();
        services.AddSingleton<IManufacturerModule, LgManufacturerModule>();
        services.AddSingleton<IManufacturerModule, NokiaManufacturerModule>();
        services.AddSingleton<IManufacturerModule, LenovoManufacturerModule>();
        services.AddSingleton<IManufacturerModule, TecnoManufacturerModule>();
        services.AddSingleton<IManufacturerModule, InfinixManufacturerModule>();
        services.AddSingleton<IManufacturerModule, MotorolaManufacturerModule>();
        services.AddSingleton<IManufacturerModule, AppleManufacturerModule>();
        services.AddSingleton<IManufacturerModule, UniversalManufacturerModule>();
        services.AddSingleton<IManufacturerModuleRegistry, ManufacturerModuleRegistry>();

        services.AddSingleton<MainViewModel>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task DependencyInjection_ResolvesFullMainViewModel_AndDisposesCleanly()
    {
        var usbDetector = new FakeUsbDeviceDetector();
        using var provider = BuildFullProvider(usbDetector);

        var mainVm = provider.GetRequiredService<MainViewModel>();
        await mainVm.InitializeAsync();

        Assert.True(usbDetector.IsMonitoring);
        Assert.Equal("No Mobile Device", mainVm.ConnectionStatusText);
        Assert.False(mainVm.IsDeviceConnected);
        Assert.Equal("Active", mainVm.ActiveModuleStatus);

        mainVm.Dispose();
        provider.Dispose();
        Assert.False(usbDetector.IsMonitoring);
    }

    [Fact]
    public void Navigation_AllSectionsAndAll13Brands_HaveValidActiveStatusWithoutStalePhase1Labels()
    {
        var usbDetector = new FakeUsbDeviceDetector();
        using var provider = BuildFullProvider(usbDetector);
        var mainVm = provider.GetRequiredService<MainViewModel>();

        foreach (var section in Enum.GetValues<NavigationSection>())
        {
            mainVm.NavigateCommand.Execute(section);
            Assert.Equal(section, mainVm.CurrentSection);
            Assert.DoesNotContain("Phase 1", mainVm.ActiveModuleStatus, StringComparison.OrdinalIgnoreCase);
            Assert.NotNull(mainVm.CurrentViewModel);
        }

        foreach (var brand in BrandCatalog.All)
        {
            mainVm.SelectBrandCommand.Execute(brand);
            Assert.Equal(NavigationSection.BrandWorkspace, mainVm.CurrentSection);
            Assert.Equal(brand.DisplayName, mainVm.BrandWorkspaceViewModel.ActiveModule?.DisplayName);
            Assert.Equal("Active (Read-Only)", mainVm.ActiveModuleStatus);
        }
    }

    [Fact]
    public async Task EndToEndDeviceArrivalAndRemoval_UpdatesMainAndBrandWorkspaces()
    {
        var xiaomiUsb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_2717&PID_FF48\MI123",
            Name = "Xiaomi Android Composite ADB Interface",
            Manufacturer = "Xiaomi",
            HardwareId = @"USB\VID_2717&PID_FF48",
            PnpClass = "AndroidUsbDeviceClass",
            Service = "WINUSB",
            Status = DeviceStatus.Connected,
            VendorId = "2717",
            ProductId = "FF48"
        };

        var currentUsb = new List<UsbDeviceInfo> { xiaomiUsb };
        var usbDetector = new FakeUsbDeviceDetector
        {
            EnumerateHandler = (_, _) => Task.FromResult<IReadOnlyList<UsbDeviceInfo>>(currentUsb.ToList())
        };

        using var provider = BuildFullProvider(usbDetector);
        var mainVm = provider.GetRequiredService<MainViewModel>();

        await mainVm.InitializeAsync();

        Assert.True(mainVm.IsDeviceConnected);
        Assert.Equal("1 Mobile Device", mainVm.ConnectionStatusText);
        Assert.NotNull(mainVm.SelectedDevice);
        Assert.Same(mainVm.SelectedDevice, mainVm.BrandWorkspaceViewModel.ConnectedDevice);

        // Simulate disconnect
        currentUsb.Clear();
        await mainVm.RefreshAllDevicesCommand.ExecuteAsync(null);

        Assert.False(mainVm.IsDeviceConnected);
        Assert.Equal("No Mobile Device", mainVm.ConnectionStatusText);
        Assert.Null(mainVm.SelectedDevice);
        Assert.Null(mainVm.BrandWorkspaceViewModel.ConnectedDevice);
    }

    private sealed class StubProcessRunner : IProcessRunner
    {
        public Task<ProcessExecutionResult> ExecuteAsync(ProcessExecutionOptions options, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProcessExecutionResult(-1, string.Empty, string.Empty, TimeSpan.Zero, StartFailed: true, ErrorMessage: "Not configured"));
    }

    private sealed class StubDriverInspectionService : IDriverInspectionService
    {
        public Task<DriverInspectionResult> InspectDriversAsync(bool includeUnknownUsb = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(new DriverInspectionResult(true, "OK", TimeSpan.Zero, Array.Empty<DriverInfo>()));

        public string BuildDiagnosticReport(DriverInspectionResult result) => string.Empty;
    }
}
