using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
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

public sealed class Phase3Milestone4Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p34-test-{Guid.NewGuid():N}");

    public Phase3Milestone4Tests()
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
    public async Task InspectAsync_ParsesAndroidFastbootZip_AndOtaZip()
    {
        var inspector = new FirmwarePackageInspector(new FileAppLogger(_tempDir));

        var fastbootZip = Path.Combine(_tempDir, "fastboot-sunfish.zip");
        using (var archive = ZipFile.Open(fastbootZip, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("android-info.txt");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("require board=sunfish\nrequire product=sunfish\nrequire version-bootloader=s5-1.0\n");
        }

        var fbMeta = await inspector.InspectAsync(fastbootZip);
        Assert.True(fbMeta.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.AndroidFastbootZip, fbMeta.Format);
        Assert.Equal("sunfish", fbMeta.Board);
        Assert.Equal("sunfish", fbMeta.Codename);
        Assert.Equal("s5-1.0", fbMeta.BuildVersion);

        var otaZip = Path.Combine(_tempDir, "ota-update.zip");
        using (var archive = ZipFile.Open(otaZip, ZipArchiveMode.Create))
        {
            var props = archive.CreateEntry("payload_properties.txt");
            await using (var writer = new StreamWriter(props.Open()))
            {
                await writer.WriteAsync("FILE_HASH=abc123\n");
            }

            var meta = archive.CreateEntry("META-INF/com/android/metadata");
            await using (var writer2 = new StreamWriter(meta.Open()))
            {
                await writer2.WriteAsync("pre-device=sunfish\npost-build=google/sunfish/sunfish:13\n");
            }
        }

        var otaMeta = await inspector.InspectAsync(otaZip);
        Assert.True(otaMeta.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.AndroidOtaZip, otaMeta.Format);
        Assert.Equal("sunfish", otaMeta.Codename);
        Assert.Contains("OTA Payload Metadata", otaMeta.IntegrityStatus);
    }

    [Fact]
    public async Task InspectAsync_ParsesSamsungTarMd5_QualcommXml_AndMediaTekScatter()
    {
        var inspector = new FirmwarePackageInspector(new FileAppLogger(_tempDir));

        // 1. Samsung TAR.MD5 with valid header + trailing MD5
        var tarMd5Path = Path.Combine(_tempDir, "AP_SM-G991B_test.tar.md5");
        var tarPayload = new byte[1024];
        Encoding.ASCII.GetBytes("boot.img").CopyTo(tarPayload, 0);
        Encoding.ASCII.GetBytes("ustar").CopyTo(tarPayload, 257);
        var md5Hex = Convert.ToHexString(MD5.HashData(tarPayload)).ToLowerInvariant();
        var footerBytes = Encoding.ASCII.GetBytes($"{md5Hex}  AP_SM-G991B_test.tar\n");

        await using (var fs = File.Create(tarMd5Path))
        {
            await fs.WriteAsync(tarPayload);
            await fs.WriteAsync(footerBytes);
        }

        var samMeta = await inspector.InspectAsync(tarMd5Path);
        Assert.True(samMeta.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.SamsungTarMd5, samMeta.Format);
        Assert.Equal("Samsung", samMeta.Manufacturer);
        Assert.Equal("SM-G991B", samMeta.Model);
        Assert.Equal("Verified (MD5 Match)", samMeta.IntegrityStatus);

        // 2. Qualcomm XML
        var qcomXmlPath = Path.Combine(_tempDir, "rawprogram0.xml");
        await File.WriteAllTextAsync(qcomXmlPath, "<data><program SECTOR_SIZE_IN_BYTES=\"4096\" label=\"boot\" /></data>");
        var qcomMeta = await inspector.InspectAsync(qcomXmlPath);
        Assert.True(qcomMeta.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.QualcommXml, qcomMeta.Format);
        Assert.Equal("Qualcomm", qcomMeta.Platform);

        // 3. MediaTek scatter
        var mtkPath = Path.Combine(_tempDir, "MT6765_Android_scatter.txt");
        await File.WriteAllTextAsync(mtkPath, "- general: MTK_PLATFORM_CFG\n  platform: MT6765\n  project: merlin\n");
        var mtkMeta = await inspector.InspectAsync(mtkPath);
        Assert.True(mtkMeta.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.MediaTekScatter, mtkMeta.Format);
        Assert.Equal("MediaTek", mtkMeta.Platform);
        Assert.Equal("MT6765", mtkMeta.Board);
        Assert.Equal("merlin", mtkMeta.Codename);
    }

    [Fact]
    public async Task InspectAsync_RejectsCorruptZip_MalformedXml_ZipSlip_Oversized_Unsupported_AndCancellation()
    {
        var logger = new FileAppLogger(_tempDir);
        var inspector = new FirmwarePackageInspector(logger);

        // Corrupt ZIP
        var corruptZip = Path.Combine(_tempDir, "corrupt.zip");
        await File.WriteAllBytesAsync(corruptZip, [1, 2, 3, 4, 5]);
        var corruptRes = await inspector.InspectAsync(corruptZip);
        Assert.False(corruptRes.IsValidPackage);

        // Malformed XML
        var badXml = Path.Combine(_tempDir, "rawprogram_bad.xml");
        await File.WriteAllTextAsync(badXml, "<data><program>");
        var xmlRes = await inspector.InspectAsync(badXml);
        Assert.False(xmlRes.IsValidPackage);

        // ZIP Slip path traversal
        var slipZip = Path.Combine(_tempDir, "slip.zip");
        using (var archive = ZipFile.Open(slipZip, ZipArchiveMode.Create))
        {
            var e = archive.CreateEntry("../../evil.txt");
            await using var w = new StreamWriter(e.Open());
            await w.WriteAsync("bad");
        }
        var slipRes = await inspector.InspectAsync(slipZip);
        Assert.False(slipRes.IsValidPackage);
        Assert.Contains(slipRes.Issues, i => i.Code == "ZIP_SLIP_DETECTED");

        // Oversized archive
        var smallLimitInspector = new FirmwarePackageInspector(logger, maxArchiveBytes: 10);
        var overRes = await smallLimitInspector.InspectAsync(slipZip);
        Assert.False(overRes.IsValidPackage);
        Assert.Contains(overRes.Issues, i => i.Code == "ARCHIVE_TOO_LARGE");

        // Unsupported format
        var unsupported = Path.Combine(_tempDir, "image.iso");
        await File.WriteAllTextAsync(unsupported, "dummy");
        var unsupRes = await inspector.InspectAsync(unsupported);
        Assert.False(unsupRes.IsValidPackage);
        Assert.Equal(FirmwarePackageFormat.Unknown, unsupRes.Format);

        // Cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => inspector.InspectAsync(slipZip, cts.Token));
    }

    [Fact]
    public void CompatibilityValidator_EvaluatesExact_Warning_Incompatible_Unknown_AndManufacturerOnly()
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
            ChipsetInfo = new DeviceChipsetInfo
            {
                Vendor = "Qualcomm",
                Platform = "sm6150",
                Board = "sunfish"
            }
        };

        var exactPkg = new FirmwarePackageMetadata
        {
            FilePath = "fb.zip",
            FileName = "fb.zip",
            Format = FirmwarePackageFormat.AndroidFastbootZip,
            Manufacturer = "Google",
            Codename = "sunfish",
            Model = "sunfish",
            Board = "sunfish",
            IsValidPackage = true
        };
        Assert.Equal(CompatibilityVerdict.Compatible, validator.Validate(exactPkg, device).Verdict);

        // Model mismatch -> Incompatible
        var wrongModel = exactPkg with { Codename = "oriole", Model = "oriole", Board = "sunfish" };
        Assert.Equal(CompatibilityVerdict.Incompatible, validator.Validate(wrongModel, device).Verdict);

        // Board mismatch -> Incompatible
        var wrongBoard = exactPkg with { Board = "raven" };
        Assert.Equal(CompatibilityVerdict.Incompatible, validator.Validate(wrongBoard, device).Verdict);

        // Unknown device -> InsufficientData
        Assert.Equal(CompatibilityVerdict.InsufficientData, validator.Validate(exactPkg, null).Verdict);

        // Partial metadata (no manufacturer on package, partial confidence) -> Warning
        var partialPkg = exactPkg with { Manufacturer = "Unknown" };
        var partialRes = validator.Validate(partialPkg, device);
        Assert.Equal(CompatibilityVerdict.Warning, partialRes.Verdict);

        // Manufacturer-only match -> InsufficientData (never Compatible)
        var mfgOnlyPkg = new FirmwarePackageMetadata
        {
            FilePath = "sam.tar.md5",
            FileName = "sam.tar.md5",
            Format = FirmwarePackageFormat.SamsungTarMd5,
            Manufacturer = "Google",
            Model = "Unknown",
            Board = "Unknown",
            IsValidPackage = true
        };
        Assert.Equal(CompatibilityVerdict.InsufficientData, validator.Validate(mfgOnlyPkg, device).Verdict);
    }

    [Fact]
    public async Task DependencyInjection_AndBrandWorkspaceViewModel_InspectValidateAndClearCleanly()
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
        var logger = provider.GetRequiredService<IAppLogger>();

        var fastbootZip = Path.Combine(_tempDir, "fb-test.zip");
        using (var archive = ZipFile.Open(fastbootZip, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("android-info.txt");
            await using var writer = new StreamWriter(entry.Open());
            await writer.WriteAsync("require board=sunfish\nrequire product=sunfish\n");
        }

        var vm = new BrandWorkspaceViewModel(
            logger,
            new StubFilePicker(fastbootZip),
            provider.GetRequiredService<IManufacturerModuleRegistry>(),
            firmwareInspector: inspector,
            compatibilityValidator: validator);

        Assert.False(vm.IsServicingEnabled);

        await vm.SelectFirmwareCommand.ExecuteAsync(null);
        Assert.True(vm.HasFirmwareSelected);
        Assert.NotNull(vm.InspectedFirmware);
        Assert.Equal("fb-test.zip", vm.SelectedFirmwareFileName);
        Assert.Equal(CompatibilityVerdict.InsufficientData, vm.CompatibilityResult.Verdict);

        vm.ClearFirmwareCommand.Execute(null);
        Assert.False(vm.HasFirmwareSelected);
        Assert.Null(vm.InspectedFirmware);
        Assert.Equal(CompatibilityVerdict.InsufficientData, vm.CompatibilityResult.Verdict);
    }

    private sealed class StubFilePicker : IFilePickerService
    {
        private readonly string _path;

        public StubFilePicker(string path) => _path = path;
        public string? PickFirmwareFile() => _path;
        public string? PickExecutableFile(string title, string expectedFileName) => null;
        public string? PickSaveReportFile(string defaultFileName) => null;
    }
}
