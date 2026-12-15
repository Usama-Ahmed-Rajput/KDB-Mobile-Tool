using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using KDBMobileTool.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.Tests;

public sealed class Phase3Milestone6Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p36-test-{Guid.NewGuid():N}");

    public Phase3Milestone6Tests()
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

    private static UnifiedDeviceInfo CreateHealthyDevice() =>
        new()
        {
            StableId = "serial:G1",
            Manufacturer = "Google",
            Model = "Pixel 4a",
            SerialNumber = "G1",
            ConnectionMode = UnifiedConnectionMode.Adb,
            AdbInfo = new AdbDeviceInfo { Serial = "G1", State = AdbDeviceState.Device, Manufacturer = "Google", Model = "Pixel 4a" },
            DriverInfo = new DriverInfo
            {
                DeviceId = @"USB\VID_18D1&PID_4EE7\G1",
                DeviceName = "Android ADB",
                DriverProvider = "Google",
                DriverVersion = "11.0",
                Status = new DriverStatus(DriverHealthStatus.Healthy, 0, "Healthy")
            }
        };

    [Fact]
    public async Task PreflightGuard_BlocksDisconnected_BrokenDriver_UnauthorizedAdb_IncompatibleFirmware_AndWriteOps()
    {
        var logger = new FileAppLogger(_tempDir);
        var auditPath = Path.Combine(_tempDir, "audit.json");
        var audit = new JsonServicingAuditLogger(logger, auditPath);
        var guard = new ServicingPreflightGuard(audit, logger);

        // 1. Disconnected
        var r1 = await guard.EvaluateAsync(new ServicingPreflightRequest("Diag", null));
        Assert.False(r1.CanProceed);
        Assert.Contains(r1.Gates, g => g.GateId == "GATE-DEV" && g.Status == PreflightGateStatus.Blocked);

        // 2. Broken driver
        var badDriver = CreateHealthyDevice() with
        {
            DriverInfo = new DriverInfo
            {
                DeviceId = "USB\\1",
                DeviceName = "ADB",
                Status = new DriverStatus(DriverHealthStatus.MissingDriver, 28, "Missing Driver (Code 28)")
            }
        };
        var r2 = await guard.EvaluateAsync(new ServicingPreflightRequest("Diag", badDriver));
        Assert.False(r2.CanProceed);
        Assert.Contains(r2.Gates, g => g.GateId == "GATE-DRV" && g.Status == PreflightGateStatus.Blocked);

        // 3. Unauthorized ADB
        var unauth = CreateHealthyDevice() with
        {
            ConnectionMode = UnifiedConnectionMode.AdbUnauthorized,
            AdbInfo = new AdbDeviceInfo { Serial = "G1", State = AdbDeviceState.Unauthorized }
        };
        var r3 = await guard.EvaluateAsync(new ServicingPreflightRequest("Diag", unauth));
        Assert.False(r3.CanProceed);
        Assert.Contains(r3.Gates, g => g.GateId == "GATE-ADB" && g.Status == PreflightGateStatus.Blocked);

        // 4. Incompatible firmware
        var fw = new FirmwarePackageMetadata { FilePath = "x.zip", FileName = "x.zip", IsValidPackage = true };
        var badComp = new CompatibilityCheckResult { Verdict = CompatibilityVerdict.Incompatible, Explanation = "Wrong model" };
        var r4 = await guard.EvaluateAsync(new ServicingPreflightRequest("Diag", CreateHealthyDevice(), Firmware: fw, Compatibility: badComp));
        Assert.False(r4.CanProceed);
        Assert.Contains(r4.Gates, g => g.GateId == "GATE-FW" && g.Status == PreflightGateStatus.Blocked);

        // 5. Write/flash operation blocked in Phase 3.6 even with healthy device
        var r5 = await guard.EvaluateAsync(new ServicingPreflightRequest("Flash", CreateHealthyDevice(), IsReadOnlyOperation: false));
        Assert.False(r5.CanProceed);
        Assert.Contains(r5.Gates, g => g.GateId == "GATE-AUTH" && g.Status == PreflightGateStatus.Blocked);

        Assert.Equal(5, audit.GetRecentEntries().Count);
    }

    [Fact]
    public async Task PreflightGuard_PassesReadOnlyWithHealthyDeviceAndCompatibleFirmware_AndHonorsCancellation()
    {
        var logger = new FileAppLogger(_tempDir);
        var audit = new JsonServicingAuditLogger(logger, Path.Combine(_tempDir, "audit2.json"));
        var guard = new ServicingPreflightGuard(audit, logger);

        var fw = new FirmwarePackageMetadata { FilePath = "fb.zip", FileName = "fb.zip", IsValidPackage = true };
        var comp = new CompatibilityCheckResult { Verdict = CompatibilityVerdict.Compatible, MatchScore = 100, Explanation = "Verified" };

        var res = await guard.EvaluateAsync(new ServicingPreflightRequest(
            "Read-Only Inspection",
            CreateHealthyDevice(),
            Firmware: fw,
            Compatibility: comp,
            IsReadOnlyOperation: true));

        Assert.True(res.CanProceed);
        Assert.Equal(PreflightGateStatus.Passed, res.OverallStatus);
        Assert.Equal("serial:G1", res.LockedDeviceStableId);
        Assert.Equal("G1", res.LockedDeviceSerial);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            guard.EvaluateAsync(new ServicingPreflightRequest("Test", null), cts.Token));
    }

    [Fact]
    public async Task JsonServicingAuditLogger_RecoversFromCorruptJson_AndSanitizesSensitiveTokens()
    {
        var logger = new FileAppLogger(_tempDir);
        var auditPath = Path.Combine(_tempDir, "corrupt-audit.json");
        await File.WriteAllTextAsync(auditPath, "{ invalid json !!!");

        var audit = new JsonServicingAuditLogger(logger, auditPath);
        Assert.Empty(audit.GetRecentEntries());

        await audit.RecordAsync(new ServicingAuditEntry(
            "a1",
            DateTimeOffset.UtcNow,
            "Check token=secret-tok-99",
            "serial:1",
            "Pixel",
            PreflightGateStatus.Passed,
            "OK password=hidden-pass"));

        var reloaded = new JsonServicingAuditLogger(logger, auditPath);
        var entry = Assert.Single(reloaded.GetRecentEntries());
        Assert.DoesNotContain("secret-tok-99", entry.OperationName);
        Assert.DoesNotContain("hidden-pass", entry.Summary);
        Assert.Contains("[REDACTED]", entry.Summary);
    }

    [Fact]
    public async Task DependencyInjection_AndBrandWorkspaceViewModel_RunPreflightCheckCommand()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger(_tempDir));
        services.AddSingleton<IServicingAuditLogger>(sp =>
            new JsonServicingAuditLogger(sp.GetRequiredService<IAppLogger>(), Path.Combine(_tempDir, "di-audit.json")));
        services.AddSingleton<IServicingPreflightGuard, ServicingPreflightGuard>();
        services.AddSingleton<IManufacturerModule, UniversalManufacturerModule>();
        services.AddSingleton<IManufacturerModuleRegistry, ManufacturerModuleRegistry>();

        using var provider = services.BuildServiceProvider();
        var guard = provider.GetRequiredService<IServicingPreflightGuard>();

        var vm = new BrandWorkspaceViewModel(
            provider.GetRequiredService<IAppLogger>(),
            null,
            provider.GetRequiredService<IManufacturerModuleRegistry>(),
            preflightGuard: guard);

        await vm.RunPreflightCheckCommand.ExecuteAsync(null);
        Assert.NotNull(vm.PreflightResult);
        Assert.False(vm.PreflightResult.CanProceed);
        Assert.Contains("Preflight blocked", vm.PreflightSummaryText);
    }
}
