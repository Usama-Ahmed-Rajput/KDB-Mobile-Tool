using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.Tests;

public sealed class ManufacturerModuleTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-oem-test-{Guid.NewGuid():N}");

    public ManufacturerModuleTests()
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

    private static ServiceProvider BuildModuleProvider()
    {
        var services = new ServiceCollection();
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
        return services.BuildServiceProvider();
    }

    [Fact]
    public void DependencyInjection_RegistersAll13ManufacturerModules()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();

        Assert.Equal(13, registry.Modules.Count);
        foreach (var brand in BrandCatalog.All)
        {
            var module = registry.GetByBrandId(brand.Id);
            Assert.NotNull(module);
            Assert.Equal(brand.DisplayName, module.DisplayName);
        }
    }

    [Fact]
    public void RegistryLookup_HandlesUnknownBrand_AndResolvesUnknownDeviceToUniversal()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();

        Assert.Null(registry.GetByBrandId("nonexistent_oem"));
        Assert.Null(registry.GetByBrandId(null));

        var genericAndroid = new UnifiedDeviceInfo
        {
            StableId = "serial:GEN001",
            Manufacturer = "CustomOEM",
            Model = "Generic Device",
            ConnectionMode = UnifiedConnectionMode.Adb
        };

        var resolved = registry.ResolveForDevice(genericAndroid);
        Assert.Equal("universal", resolved.BrandId);
    }

    [Fact]
    public void ApplePlatformSeparation_ExcludesAdbAndFastboot_AndDoesNotMatchUniversal()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();

        var appleModule = registry.GetByBrandId("apple")!;
        Assert.Contains(appleModule.SupportedProtocols,
            p => p.Protocol == ServicingProtocol.Adb && p.SupportLevel == ProtocolSupportLevel.Unsupported);
        Assert.Contains(appleModule.SupportedProtocols,
            p => p.Protocol == ServicingProtocol.Fastboot && p.SupportLevel == ProtocolSupportLevel.Unsupported);

        var iphone = new UnifiedDeviceInfo
        {
            StableId = "serial:APPLE01",
            Manufacturer = "Apple Inc.",
            Model = "Apple Mobile Device",
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_05AC&PID_12A8\APPLE01",
                VendorId = "05AC",
                ProductId = "12A8",
                MobileCategory = MobileDeviceCategory.AppleMobile
            },
            ConnectionMode = UnifiedConnectionMode.UsbMtp
        };

        var resolved = registry.ResolveForDevice(iphone);
        Assert.Equal("apple", resolved.BrandId);
        Assert.False(registry.GetByBrandId("universal")!.MatchesDevice(iphone));
    }

    [Fact]
    public void ProtocolCapabilityFiltering_FiltersByActiveConnectionMode()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();
        var xiaomi = registry.GetByBrandId("xiaomi")!;

        var adbDevice = new UnifiedDeviceInfo
        {
            StableId = "serial:XM1",
            Manufacturer = "Xiaomi",
            ConnectionMode = UnifiedConnectionMode.Adb
        };
        var adbCaps = xiaomi.GetAvailableCapabilitiesForDevice(adbDevice);
        Assert.Contains(adbCaps, c => c.Id == "diag.adb_props");
        Assert.DoesNotContain(adbCaps, c => c.Id == "diag.fastboot_vars");

        var fbDevice = adbDevice with { ConnectionMode = UnifiedConnectionMode.Fastboot };
        var fbCaps = xiaomi.GetAvailableCapabilitiesForDevice(fbDevice);
        Assert.Contains(fbCaps, c => c.Id == "diag.fastboot_vars");
        Assert.DoesNotContain(fbCaps, c => c.Id == "diag.adb_props");
    }

    [Fact]
    public void SamsungModule_MarksFastbootUnsupported_AndDownloadModeFuturePhase()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();
        var samsung = registry.GetByBrandId("samsung")!;

        Assert.Contains(samsung.SupportedProtocols,
            p => p.Protocol == ServicingProtocol.Fastboot && p.SupportLevel == ProtocolSupportLevel.Unsupported);
        Assert.Contains(samsung.SupportedProtocols,
            p => p.Protocol == ServicingProtocol.SamsungDownloadMode && p.SupportLevel == ProtocolSupportLevel.FuturePhase);
    }

    [Fact]
    public async Task BrandWorkspaceViewModel_UpdatesDynamicallyOnBrandAndDeviceChange()
    {
        using var provider = BuildModuleProvider();
        var registry = provider.GetRequiredService<IManufacturerModuleRegistry>();
        var vm = new BrandWorkspaceViewModel(new FileAppLogger(_tempDir), registry: registry);

        var samsungProfile = BrandCatalog.All.First(b => b.Id == "samsung");
        vm.SelectedBrand = samsungProfile;

        Assert.NotNull(vm.ActiveModule);
        Assert.Equal("samsung", vm.ActiveModule.BrandId);
        Assert.NotEmpty(vm.Protocols);
        Assert.NotEmpty(vm.AvailableCapabilities);
        Assert.NotEmpty(vm.UnavailableCapabilities);
        Assert.All(vm.UnavailableCapabilities, c => Assert.False(c.IsActionAvailable));

        // Connect matching Samsung device
        vm.ConnectedDevice = new UnifiedDeviceInfo
        {
            StableId = "serial:SM01",
            Manufacturer = "Samsung",
            Model = "Galaxy S23",
            ConnectionMode = UnifiedConnectionMode.Adb
        };
        Assert.Contains("Matched connected", vm.DeviceMatchStatus);

        // Selecting an unavailable capability is a no-op
        var unavailable = vm.UnavailableCapabilities.First();
        await vm.RunDiagnosticCommand.ExecuteAsync(unavailable);
        Assert.False(vm.IsRunningDiagnostic);
    }
}
