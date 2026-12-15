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

public sealed class Phase3Milestone3Tests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-p33-test-{Guid.NewGuid():N}");

    public Phase3Milestone3Tests()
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
            new AppleManufacturerModule(),
            new UniversalManufacturerModule()
        ]);

    [Fact]
    public async Task RuleEngine_ClassifiesDisconnected_Healthy_Warning_AndCriticalHealth()
    {
        var logger = new FileAppLogger(_tempDir);
        var registry = CreateRegistry();
        var intelligence = new DeviceIntelligenceService(registry, logger);
        using var engine = new DiagnosticRuleEngine(intelligence, registry, logger);

        // 1. Disconnected
        var disconnected = await engine.EvaluateAsync(null);
        Assert.Equal(OverallDeviceHealth.Disconnected, disconnected.OverallHealth);
        Assert.Contains(disconnected.Findings, f => f.CheckId == "USB-000");

        // 2. Healthy (Authorized ADB + Healthy Driver)
        var healthyDevice = new UnifiedDeviceInfo
        {
            StableId = "serial:MI100",
            Manufacturer = "Xiaomi",
            Model = "2201117TY",
            SerialNumber = "MI100",
            ConnectionMode = UnifiedConnectionMode.Adb,
            UsbInfo = new UsbDeviceInfo
            {
                DeviceId = @"USB\VID_2717&PID_FF48\MI100",
                Name = "Xiaomi ADB",
                VendorId = "2717",
                ProductId = "FF48",
                MobileCategory = MobileDeviceCategory.AdbInterface
            },
            AdbInfo = new AdbDeviceInfo
            {
                Serial = "MI100",
                State = AdbDeviceState.Device,
                Manufacturer = "Xiaomi",
                Model = "2201117TY",
                AndroidVersion = "13",
                SdkVersion = "33",
                BoardPlatform = "bengal"
            },
            ChipsetInfo = new DeviceChipsetInfo { Vendor = "Qualcomm", Platform = "bengal", Source = "ADB" },
            DriverInfo = new DriverInfo
            {
                DeviceId = @"USB\VID_2717&PID_FF48\MI100",
                DeviceName = "Xiaomi ADB",
                DriverProvider = "Xiaomi",
                DriverVersion = "1.0",
                Status = new DriverStatus(DriverHealthStatus.Healthy, 0, "Healthy")
            }
        };

        var healthy = await engine.EvaluateAsync(healthyDevice);
        Assert.Equal(OverallDeviceHealth.Healthy, healthy.OverallHealth);
        Assert.Equal(0, healthy.CriticalCount);
        Assert.Equal(0, healthy.WarningCount);

        // 3. Warning (Unauthorized ADB)
        var unauthDevice = healthyDevice with
        {
            ConnectionMode = UnifiedConnectionMode.AdbUnauthorized,
            AdbInfo = new AdbDeviceInfo { Serial = "MI100", State = AdbDeviceState.Unauthorized }
        };
        var warning = await engine.EvaluateAsync(unauthDevice);
        Assert.Equal(OverallDeviceHealth.Warning, warning.OverallHealth);
        Assert.Contains(warning.Findings, f => f.CheckId == "ADB-002" && f.Severity == DiagnosticRuleSeverity.Warning);

        // 4. Critical (Missing Driver Code 28)
        var brokenDriverDevice = healthyDevice with
        {
            DriverInfo = new DriverInfo
            {
                DeviceId = @"USB\VID_2717&PID_FF48\MI100",
                DeviceName = "Xiaomi ADB",
                Status = new DriverStatus(DriverHealthStatus.MissingDriver, 28, "Missing Driver (Code 28)")
            }
        };
        var critical = await engine.EvaluateAsync(brokenDriverDevice);
        Assert.Equal(OverallDeviceHealth.Critical, critical.OverallHealth);
        Assert.Contains(critical.Findings, f => f.CheckId == "DRV-002" && f.Severity == DiagnosticRuleSeverity.Critical);
    }

    [Fact]
    public async Task RuleEngine_PreventsConcurrentScans_AndHonorsCancellation()
    {
        var logger = new FileAppLogger(_tempDir);
        var tcs = new TaskCompletionSource<DeviceIntelligenceResult>();
        var blockingIntelligence = new BlockingIntelligenceService(tcs.Task);
        using var engine = new DiagnosticRuleEngine(blockingIntelligence, CreateRegistry(), logger);

        var firstScan = engine.EvaluateAsync(null);
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.EvaluateAsync(null));

        tcs.SetResult(new DeviceIntelligenceResult());
        await firstScan;

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => engine.EvaluateAsync(null, cts.Token));
    }

    [Fact]
    public async Task JsonDiagnosticHistoryService_PersistsFiltersSanitizes_AndRecoversFromCorruptJson()
    {
        var logger = new FileAppLogger(_tempDir);
        var historyPath = Path.Combine(_tempDir, "diagnostic-history.json");

        // Corrupt JSON recovery
        await File.WriteAllTextAsync(historyPath, "{ invalid json !!!");
        var corruptRecoveryService = new JsonDiagnosticHistoryService(logger, historyPath);
        Assert.Empty(corruptRecoveryService.GetHistory());

        // Record & sanitize
        var session = new DiagnosticSessionSummary
        {
            DeviceStableId = "serial:SAM55",
            DeviceDisplayName = "Samsung Galaxy",
            Manufacturer = "Samsung",
            ConnectionMode = "ADB",
            OverallHealth = OverallDeviceHealth.Warning,
            SummaryText = "Check token=secret-abc-123 password=pass-xyz",
            Findings =
            [
                new DiagnosticRuleResult
                {
                    CheckId = "ADB-002",
                    Category = "ADB",
                    Severity = DiagnosticRuleSeverity.Warning,
                    Description = "Unauthorized api_key=my-key",
                    Evidence = "ADB",
                    RecommendedAction = "Accept RSA prompt"
                }
            ]
        };

        await corruptRecoveryService.RecordSessionAsync(session);

        // Reload from disk
        var reloaded = new JsonDiagnosticHistoryService(logger, historyPath);
        var items = reloaded.GetHistory(deviceStableId: "serial:SAM55", searchFilter: "Samsung");
        var saved = Assert.Single(items);
        Assert.DoesNotContain("secret-abc-123", saved.SummaryText);
        Assert.DoesNotContain("pass-xyz", saved.SummaryText);
        Assert.DoesNotContain("my-key", saved.Findings[0].Description);
        Assert.Contains("[REDACTED]", saved.SummaryText);

        await reloaded.ClearHistoryAsync();
        Assert.Empty(reloaded.GetHistory());
    }

    [Fact]
    public async Task DiagnosticReportService_IncludesSessionFindingsAndSanitizes()
    {
        var reportService = new DiagnosticReportService(new FakeSettingsService());
        var session = new DiagnosticSessionSummary
        {
            OverallHealth = OverallDeviceHealth.Warning,
            Findings =
            [
                new DiagnosticRuleResult
                {
                    CheckId = "DRV-002",
                    Category = "Driver",
                    Severity = DiagnosticRuleSeverity.Critical,
                    Description = "Driver missing password=hidden-val",
                    Evidence = "WMI PnP",
                    RecommendedAction = "Install official driver"
                }
            ]
        };

        var report = reportService.BuildReport(null, diagnosticSession: session);
        var md = reportService.FormatAsMarkdown(report);
        var json = reportService.FormatAsJson(report);

        Assert.Equal("Warning", report.OverallHealth);
        Assert.Single(report.DetailedFindings);
        Assert.Contains("## Diagnostic Findings", md);
        Assert.Contains("[Critical] DRV-002 (Driver)", md);
        Assert.DoesNotContain("hidden-val", md);
        Assert.DoesNotContain("hidden-val", json);
    }

    [Fact]
    public async Task DiagnosticsViewModel_RunsFiltersExportsAndResolvesViaDependencyInjection()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger(_tempDir));
        services.AddSingleton<IManufacturerModule, UniversalManufacturerModule>();
        services.AddSingleton<IManufacturerModuleRegistry, ManufacturerModuleRegistry>();
        services.AddSingleton<IDeviceIntelligenceService, DeviceIntelligenceService>();
        services.AddSingleton<IDiagnosticRuleEngine, DiagnosticRuleEngine>();
        services.AddSingleton<IDiagnosticHistoryService>(sp =>
            new JsonDiagnosticHistoryService(sp.GetRequiredService<IAppLogger>(), Path.Combine(_tempDir, "vm-history.json")));
        services.AddSingleton<IDispatcherService, FakeDispatcherService>();
        services.AddSingleton<DiagnosticsViewModel>();

        using var provider = services.BuildServiceProvider();
        using var vm = provider.GetRequiredService<DiagnosticsViewModel>();

        await vm.RunDiagnosticsCommand.ExecuteAsync(null);
        Assert.NotNull(vm.CurrentSession);
        Assert.True(vm.HasFindings);
        Assert.Single(vm.HistorySessions);

        vm.SelectedSeverityFilter = "Critical";
        Assert.Empty(vm.FilteredFindings);
        Assert.True(vm.IsEmpty);

        vm.SelectedSeverityFilter = "Information";
        Assert.NotEmpty(vm.FilteredFindings);
        Assert.False(vm.IsEmpty);

        await vm.ClearHistoryCommand.ExecuteAsync(null);
        Assert.Empty(vm.HistorySessions);
    }

    private sealed class BlockingIntelligenceService : IDeviceIntelligenceService
    {
        private readonly Task<DeviceIntelligenceResult> _task;

        public BlockingIntelligenceService(Task<DeviceIntelligenceResult> task)
        {
            _task = task;
        }

        public DeviceIntelligenceResult Analyze(UnifiedDeviceInfo? device) => new();

        public async Task<DeviceIntelligenceResult> AnalyzeAsync(UnifiedDeviceInfo? device, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return await _task.ConfigureAwait(false);
        }
    }
}
