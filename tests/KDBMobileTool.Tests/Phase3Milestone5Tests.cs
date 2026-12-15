using System.IO.Compression;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Firmware;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using KDBMobileTool.Tests.Fakes;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.Tests;

public sealed class Phase3Milestone5Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p35-test-{Guid.NewGuid():N}");

    public Phase3Milestone5Tests()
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
    public async Task InspectAsync_ExtractsOtaFingerprint_AndroidVersion_SecurityPatch_Region_AndFieldOrigins()
    {
        var inspector = new FirmwarePackageInspector(new FileAppLogger(_tempDir));
        var otaPath = Path.Combine(_tempDir, "ota-p35.zip");

        using (var archive = ZipFile.Open(otaPath, ZipArchiveMode.Create))
        {
            var meta = archive.CreateEntry("META-INF/com/android/metadata");
            await using (var w1 = new StreamWriter(meta.Open()))
            {
                await w1.WriteAsync(
                    "pre-device=sunfish\n" +
                    "post-build=google/sunfish/sunfish:13/TQ3A.230805.001/10316531:user/release-keys\n" +
                    "post-security-patch-level=2023-08-05\n" +
                    "ota-region=US\n");
            }

            var bin = archive.CreateEntry("payload.bin");
            await using (var w2 = new StreamWriter(bin.Open()))
            {
                await w2.WriteAsync("dummy-payload");
            }
        }

        var result = await inspector.InspectAsync(otaPath);

        Assert.True(result.IsValidPackage);
        Assert.Equal("Google", result.Manufacturer, ignoreCase: true);
        Assert.Equal("13", result.AndroidVersion);
        Assert.Equal("2023-08-05", result.SecurityPatchLevel);
        Assert.Equal("TQ3A.230805.001", result.BuildNumber);
        Assert.Equal("US", result.Region);
        Assert.Contains("payload.bin", result.DetectedImages);
        Assert.Equal(2, result.EntryCount);
        Assert.Equal(PropertyOrigin.Detected, result.FieldOrigins["SecurityPatchLevel"]);
        Assert.Equal(PropertyOrigin.Inferred, result.FieldOrigins["Manufacturer"]);
        Assert.Equal(PropertyOrigin.Unavailable, result.FieldOrigins["Board"]);
    }

    [Fact]
    public async Task InspectAsync_DetectsConflictingMetadata_IncompleteFastboot_CorruptZip_AndOversized()
    {
        var logger = new FileAppLogger(_tempDir);
        var inspector = new FirmwarePackageInspector(logger);

        // Incomplete Fastboot ZIP (no .img) + conflicting board keys
        var fbZip = Path.Combine(_tempDir, "fb-conflict.zip");
        using (var archive = ZipFile.Open(fbZip, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("android-info.txt");
            await using var w = new StreamWriter(entry.Open());
            await w.WriteAsync("require board=sunfish\nrequire board=oriole\nrequire product=sunfish\n");
        }

        var fbMeta = await inspector.InspectAsync(fbZip);
        Assert.True(fbMeta.IsValidPackage);
        Assert.Contains(fbMeta.Issues, i => i.Code == "CONFLICTING_METADATA");
        Assert.Contains(fbMeta.Issues, i => i.Code == "INCOMPLETE_PACKAGE");

        // Corrupt ZIP
        var corrupt = Path.Combine(_tempDir, "bad.zip");
        await File.WriteAllBytesAsync(corrupt, [0x00, 0xFF, 0x10]);
        Assert.False((await inspector.InspectAsync(corrupt)).IsValidPackage);

        // Oversized
        var strictInspector = new FirmwarePackageInspector(logger, maxArchiveBytes: 5);
        var over = await strictInspector.InspectAsync(fbZip);
        Assert.False(over.IsValidPackage);
        Assert.Contains(over.Issues, i => i.Code == "ARCHIVE_TOO_LARGE");

        // Cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => inspector.InspectAsync(fbZip, cts.Token));
    }

    [Fact]
    public void CompatibilityValidator_ComputesMatchScore_HandlesRegionAndConflicts_AndUnknownDevice()
    {
        var validator = new FirmwareCompatibilityValidator();

        var device = new UnifiedDeviceInfo
        {
            StableId = "serial:G1",
            Manufacturer = "Google",
            Model = "Pixel 4a",
            SerialNumber = "G1",
            ConnectionMode = UnifiedConnectionMode.Adb,
            AdbInfo = new AdbDeviceInfo
            {
                Serial = "G1",
                State = AdbDeviceState.Device,
                Manufacturer = "Google",
                Model = "Pixel 4a",
                DeviceCodename = "sunfish",
                BoardPlatform = "sm6150"
            },
            ChipsetInfo = new DeviceChipsetInfo { Vendor = "Qualcomm", Platform = "sm6150", Board = "sunfish" }
        };

        var compatiblePkg = new FirmwarePackageMetadata
        {
            FilePath = "fb.zip",
            FileName = "fb.zip",
            Format = FirmwarePackageFormat.AndroidFastbootZip,
            Manufacturer = "Google",
            Codename = "sunfish",
            Model = "sunfish",
            Board = "sunfish",
            Region = "US",
            IsValidPackage = true,
            RawProperties = new Dictionary<string, string> { ["device-region"] = "US" }
        };

        var ok = validator.Validate(compatiblePkg, device);
        Assert.Equal(CompatibilityVerdict.Compatible, ok.Verdict);
        Assert.Equal(100, ok.MatchScore);

        // Region mismatch -> Incompatible (score 0)
        var wrongRegion = compatiblePkg with { Region = "EU" };
        var mismatch = validator.Validate(wrongRegion, device);
        Assert.Equal(CompatibilityVerdict.Incompatible, mismatch.Verdict);
        Assert.Equal(0, mismatch.MatchScore);

        // Conflicting device properties -> Warning
        var conflictedIntel = new DeviceIntelligenceResult
        {
            Confidence = IdentificationConfidence.Partial,
            Conflicts = ["USB VID mismatch"]
        };
        var conflicted = validator.Validate(compatiblePkg, device, conflictedIntel);
        Assert.Equal(CompatibilityVerdict.Warning, conflicted.Verdict);
        Assert.NotEmpty(conflicted.ConflictingProperties);

        // Unknown device -> InsufficientData
        Assert.Equal(CompatibilityVerdict.InsufficientData, validator.Validate(compatiblePkg, null).Verdict);
    }

    [Fact]
    public void DiagnosticReportService_SanitizesFirmwareAnalysisInJsonAndMarkdown()
    {
        var reportService = new DiagnosticReportService(new FakeSettingsService());
        var fw = new FirmwarePackageMetadata
        {
            FilePath = @"C:\Secret\token=abc123\ota.zip",
            FileName = "ota.zip",
            Format = FirmwarePackageFormat.AndroidOtaZip,
            Manufacturer = "Google",
            Model = "sunfish",
            AndroidVersion = "13",
            SecurityPatchLevel = "2023-08-05",
            BuildFingerprint = "fp password=secret-fp",
            IntegrityStatus = "Verified",
            IsValidPackage = true,
            Issues = [new FirmwareValidationIssue("WARN", "Warning", "Note api_key=my-secret-key")]
        };
        var comp = new CompatibilityCheckResult
        {
            Verdict = CompatibilityVerdict.Compatible,
            MatchScore = 100,
            Explanation = "Verified match token=hidden-tok"
        };

        var report = reportService.BuildReport(null, inspectedFirmware: fw, firmwareCompatibility: comp);
        var json = reportService.FormatAsJson(report);
        var md = reportService.FormatAsMarkdown(report);

        Assert.DoesNotContain("secret-fp", json);
        Assert.DoesNotContain("my-secret-key", json);
        Assert.DoesNotContain("hidden-tok", md);
        Assert.Contains("## Firmware Analysis & Compatibility", md);
        Assert.Contains("Score: 100%", md);
    }

    [Fact]
    public async Task DependencyInjection_ResolvesInspectorValidator_AndBrandViewModelTransitions()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger(_tempDir));
        services.AddSingleton<IFirmwarePackageInspector, FirmwarePackageInspector>();
        services.AddSingleton<IFirmwareCompatibilityValidator, FirmwareCompatibilityValidator>();
        services.AddSingleton<IManufacturerModule, UniversalManufacturerModule>();
        services.AddSingleton<IManufacturerModuleRegistry, ManufacturerModuleRegistry>();

        using var provider = services.BuildServiceProvider();
        var inspector = provider.GetRequiredService<IFirmwarePackageInspector>();
        var validator = provider.GetRequiredService<IFirmwareCompatibilityValidator>();

        var vm = new BrandWorkspaceViewModel(
            provider.GetRequiredService<IAppLogger>(),
            null,
            provider.GetRequiredService<IManufacturerModuleRegistry>(),
            firmwareInspector: inspector,
            compatibilityValidator: validator);

        Assert.False(vm.IsServicingEnabled);
        Assert.Equal("0%", vm.CompatibilityResult.ScoreDisplay);

        await vm.InspectFirmwareCommand.ExecuteAsync(null);
        Assert.Null(vm.InspectedFirmware);
    }
}
