using System.Windows;
using System.Windows.Threading;
using KDBMobileTool.App.Services;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Infrastructure.Execution;
using KDBMobileTool.Infrastructure.Firmware;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Manufacturers;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Infrastructure.Usb;
using Microsoft.Extensions.DependencyInjection;

namespace KDBMobileTool.App;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private IAppLogger? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var splash = new StartupWindow();
        splash.Show();

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        _logger = _serviceProvider.GetRequiredService<IAppLogger>();
        _logger.LogInfo("App", "Application startup (KDB MOBILE TOOL v1.0.2).");

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;

        await Task.Delay(750);

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        MainWindow = mainWindow;
        mainWindow.Show();
        splash.Close();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger?.LogInfo("App", "Application shutdown.");
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IAppLogger>(_ => new FileAppLogger());
        services.AddSingleton<ISettingsService, JsonSettingsService>();
        services.AddSingleton<IProcessRunner, AsyncProcessRunner>();
        services.AddSingleton<IDispatcherService, WpfDispatcherService>();
        services.AddSingleton<IFilePickerService, Win32FilePickerService>();
        services.AddSingleton<IConfirmationService, WpfConfirmationService>();
        services.AddSingleton<IClipboardService, WpfClipboardService>();
        services.AddSingleton<IPlatformToolsLocator, PlatformToolsLocator>();
        services.AddSingleton<IUsbDeviceDetector, WindowsUsbDeviceDetector>();
        services.AddSingleton<ISerialPortDetector, WmiSerialPortDetector>();
        services.AddSingleton<IMobileDeviceClassifier, MobileDeviceClassifier>();
        services.AddSingleton<IDriverInspectionService, WindowsDriverInspectionService>();
        services.AddSingleton<IDiagnosticReportService, DiagnosticReportService>();
        services.AddSingleton<IDeviceIntelligenceService, DeviceIntelligenceService>();
        services.AddSingleton<IDiagnosticRuleEngine, DiagnosticRuleEngine>();
        services.AddSingleton<IDiagnosticHistoryService, JsonDiagnosticHistoryService>();
        services.AddSingleton<IFirmwarePackageInspector, FirmwarePackageInspector>();
        services.AddSingleton<IFirmwareCompatibilityValidator, FirmwareCompatibilityValidator>();
        services.AddSingleton<IServicingAuditLogger, JsonServicingAuditLogger>();
        services.AddSingleton<IServicingPreflightGuard, ServicingPreflightGuard>();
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
        services.AddSingleton<MainWindow>();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError("App", "Unhandled UI dispatcher exception.", e.Exception);
    }

    private void OnCurrentDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.LogError("App", "Unhandled AppDomain exception.", ex);
        }
    }
}
