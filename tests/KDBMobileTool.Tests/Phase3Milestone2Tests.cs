using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.Tests;

public sealed class Phase3Milestone2Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p32-test-{Guid.NewGuid():N}");

    public Phase3Milestone2Tests()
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

    private static ManufacturerModuleRegistry CreateRegistry() =>
        new([
            new XiaomiManufacturerModule(),
            new SamsungManufacturerModule(),
            new HuaweiManufacturerModule(),
            new OppoManufacturerModule(),
            new VivoManufacturerModule(),
            new LgManufacturerModule(),
            new NokiaManufacturerModule(),
            new LenovoManufacturerModule(),
            new TecnoManufacturerModule(),
            new InfinixManufacturerModule(),
            new MotorolaManufacturerModule(),
            new AppleManufacturerModule(),
            new UniversalManufacturerModule()
        ]);

    [Fact]
    public void Analyze_NullOrDisconnectedDevice_ReturnsUnknownWithRecommendation()
    {
        var service = new DeviceIntelligenceService(CreateRegistry(), new FileAppLogger(_tempDir));

        var nullResult = service.Analyze(null);
        Assert.Equal(IdentificationConfidence.Unknown, nullResult.Confidence);
        Assert.NotEmpty(nullResult.MissingFields);
        Assert.NotEmpty(nullResult.Recommendations);

        var disconnected = service.Analyze(new UnifiedDeviceInfo
        {
            StableId = "serial:1",
            ConnectionMode = UnifiedConnectionMode.Disconnected
        });
        Assert.Equal(IdentificationConfidence.Unknown, disconnected.Confidence);
    }

    [Fact]
    public void Analyze_CorroboratedUsbAndAuthorizedAdb_ReturnsConfirmedWithDetectedProvenance()
    {
        var service = new DeviceIntelligenceService(CreateRegistry(), new FileAppLogger(_tempDir));
        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:MI999",
            Manufacturer = "Xiaomi",
            Model = "2201117TY",
            SerialNumber = "MI999",
            ConnectionMode = UnifiedConnectionMode.Adb,
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_2717&PID_FF48\MI999",
                Name = "Xiaomi ADB Interface",
                HardwareId = @"USB\VID_2717&PID_FF48",
                VendorId = "2717",
                ProductId = "FF48",
                MobileCategory = MobileDeviceCategory.AdbInterface
            },
            AdbInfo = new AdbDeviceInfo
            {
                Serial = "MI999",
                State = AdbDeviceState.Device,
                Manufacturer = "Xiaomi",
                Model = "2201117TY",
                AndroidVersion = "13",
                SdkVersion = "33",
                BoardPlatform = "bengal",
                Hardware = "qcom"
            },
            ChipsetInfo = new DeviceChipsetInfo
            {
                Vendor = "Qualcomm",
                Platform = "bengal",
                Board = "qcom",
                Source = "ADB"
            },
            DriverInfo = new DriverInfo
            {
                DeviceId = @"USB\VID_2717&PID_FF48\MI999",
                DeviceName = "Xiaomi ADB Interface",
                DriverProvider = "Xiaomi",
                DriverVersion = "1.0.0.1",
                Status = new DriverStatus(DriverHealthStatus.Healthy, 0, "Healthy")
            }
        };

        var result = service.Analyze(device);

        Assert.Equal(IdentificationConfidence.Confirmed, result.Confidence);
        Assert.Equal("Xiaomi", result.ResolvedBrandName);
        Assert.Equal(PropertyOrigin.Detected, result.Hardware.Manufacturer.Origin);
        Assert.Equal(PropertyOrigin.Detected, result.Hardware.ChipsetPlatform.Origin);
        Assert.Equal(PropertyOrigin.Inferred, result.Hardware.ChipsetVendor.Origin);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void Analyze_FastbootOnlyDevice_ReturnsHighConfidenceWithBootloaderState()
    {
        var service = new DeviceIntelligenceService(CreateRegistry());
        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:MOTO1",
            Manufacturer = "Motorola",
            Model = "rhode",
            SerialNumber = "MOTO1",
            ConnectionMode = UnifiedConnectionMode.Fastboot,
            FastbootInfo = new FastbootDeviceInfo
            {
                Serial = "MOTO1",
                Product = "rhode",
                UnlockedState = "yes"
            },
            ChipsetInfo = new DeviceChipsetInfo
            {
                Vendor = "Qualcomm",
                Board = "rhode",
                BootloaderState = "yes",
                Source = "Fastboot"
            }
        };

        var result = service.Analyze(device);

        Assert.Equal(IdentificationConfidence.HighConfidence, result.Confidence);
        Assert.Equal(PropertyOrigin.Detected, result.Hardware.BootloaderState.Origin);
        Assert.Equal("yes", result.Hardware.BootloaderState.Value);
        Assert.Contains("Android Version", result.MissingFields);
    }

    [Fact]
    public void Analyze_UnauthorizedAdbAndMissingDriver_EmitsPartialAndActionableRecommendations()
    {
        var service = new DeviceIntelligenceService(CreateRegistry());
        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:SAM1",
            Manufacturer = "Samsung",
            Model = "SAMSUNG Android",
            SerialNumber = "SAM1",
            ConnectionMode = UnifiedConnectionMode.AdbUnauthorized,
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_04E8&PID_6860\SAM1",
                Name = "SAMSUNG Android",
                VendorId = "04E8",
                ProductId = "6860",
                MobileCategory = MobileDeviceCategory.SamsungMobile
            },
            AdbInfo = new AdbDeviceInfo
            {
                Serial = "SAM1",
                State = AdbDeviceState.Unauthorized
            },
            DriverInfo = new DriverInfo
            {
                DeviceId = @"USB\VID_04E8&PID_6860\SAM1",
                DeviceName = "SAMSUNG Android",
                Status = new DriverStatus(DriverHealthStatus.MissingDriver, 28, "Missing Driver (Code 28)"),
                Guidance = new DriverGuidanceInfo("Samsung", "Samsung Mobile USB Driver", "Install official Samsung USB driver.", "Re-scan")
            }
        };

        var result = service.Analyze(device);

        Assert.Equal(IdentificationConfidence.Partial, result.Confidence);
        Assert.Equal("Samsung", result.ResolvedBrandName);
        Assert.Contains(result.Recommendations, r => r.Contains("RSA", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Recommendations, r => r.Contains("Samsung USB driver", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Analyze_ConflictingUsbAndAdbMetadata_FlagsConflictAndDowngradesConfidence()
    {
        var service = new DeviceIntelligenceService(CreateRegistry());
        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:CONFLICT1",
            Manufacturer = "Samsung",
            Model = "Pixel",
            SerialNumber = "CONFLICT1",
            ConnectionMode = UnifiedConnectionMode.Adb,
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_04E8&PID_6860\CONFLICT1",
                VendorId = "04E8", // Samsung VID
                ProductId = "6860"
            },
            AdbInfo = new AdbDeviceInfo
            {
                Serial = "CONFLICT1",
                State = AdbDeviceState.Device,
                Manufacturer = "Xiaomi", // Conflicts with Samsung VID 04E8
                Model = "Redmi"
            }
        };

        var result = service.Analyze(device);

        Assert.Equal(IdentificationConfidence.Partial, result.Confidence);
        Assert.NotEmpty(result.Conflicts);
        Assert.Contains(result.DiagnosticChecks, c => c.CheckName == "Metadata Consistency" && c.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public void Analyze_AppleAndUnknownDevices_HandlePlatformAndMissingDataSafely()
    {
        var service = new DeviceIntelligenceService(CreateRegistry());

        var apple = new UnifiedDeviceInfo
        {
            StableId = "usb:apple1",
            Manufacturer = "Apple",
            Model = "Apple Mobile Device USB Driver",
            ConnectionMode = UnifiedConnectionMode.UsbMtp,
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_05AC&PID_12A8\1",
                VendorId = "05AC",
                ProductId = "12A8",
                MobileCategory = MobileDeviceCategory.AppleMobile
            }
        };

        var appleResult = service.Analyze(apple);
        Assert.Equal("Apple", appleResult.ResolvedBrandName);
        Assert.Contains(appleResult.DiagnosticChecks, c => c.CheckName == "ADB Diagnostics" && c.Summary.Contains("Apple iOS", StringComparison.OrdinalIgnoreCase));

        var unknown = new UnifiedDeviceInfo { StableId = "usb:unk" };
        var unknownResult = service.Analyze(unknown);
        Assert.Equal(IdentificationConfidence.Unknown, unknownResult.Confidence);
    }

    [Fact]
    public async Task AnalyzeAsync_HonorsCancellation_AndResolvesViaDependencyInjection()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger(_tempDir));
        services.AddSingleton<IManufacturerModule, UniversalManufacturerModule>();
        services.AddSingleton<IManufacturerModuleRegistry, ManufacturerModuleRegistry>();
        services.AddSingleton<IDeviceIntelligenceService, DeviceIntelligenceService>();

        using var provider = services.BuildServiceProvider();
        var intelligence = provider.GetRequiredService<IDeviceIntelligenceService>();

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => intelligence.AnalyzeAsync(null, cts.Token));
    }
}
