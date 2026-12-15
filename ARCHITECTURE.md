# Architecture — KDB MOBILE TOOL

## Solution Structure
`KDBMobileTool.sln` separates UI, business logic, hardware/OS infrastructure, and automated tests:

1. **`KDBMobileTool.Core`** (`net8.0`)
   - **Models**: `UsbDeviceInfo`, `UnifiedDeviceInfo`, `UnifiedConnectionMode`, `DeviceChipsetInfo`, `SerialPortInfo`, `DiagnosticReport`, `DeviceIntelligenceResult`, `HardwareIntelligenceProfile`, `IdentificationConfidence`, `PropertyOrigin`, `DiagnosticRuleResult`, `DiagnosticSessionSummary`, `OverallDeviceHealth`, `FirmwarePackageMetadata`, `CompatibilityCheckResult`, `ServicingPreflightResult`, `ServicingAuditEntry`, `AdbDeviceInfo`, `FastbootDeviceInfo`, `DriverInfo`, `ManufacturerCapability`, `ProtocolSupportLevel`, `DeviceClassificationResult`, `BrandProfile` (`BrandCatalog`), `LogEntry`, `ProtocolStatusInfo`, `AppSettings`, `NavigationSection`.
   - **Interfaces**: `IUsbDeviceDetector`, `ISerialPortDetector`, `IDiagnosticReportService`, `IDeviceIntelligenceService`, `IDiagnosticRuleEngine`, `IDiagnosticHistoryService`, `IFirmwarePackageInspector`, `IFirmwareCompatibilityValidator`, `IServicingPreflightGuard`, `IServicingAuditLogger`, `IMobileDeviceClassifier`, `IDeviceManagerService`, `IUnifiedDeviceMonitorService`, `IDriverInspectionService`, `IManufacturerModule`, `IManufacturerModuleRegistry`, `IAppLogger`, `IProcessRunner`, `IPlatformToolsLocator`, `IAdbService`, `IFastbootService`, `IConfirmationService`, `IClipboardService`, `IDispatcherService`, `ISettingsService`.
   - **Services**: `DeviceManagerService`, `UnifiedDeviceMonitorService`, `SerialPortAnalyzer`, `DiagnosticReportService`, `DeviceIntelligenceService`, `DiagnosticRuleEngine`, `FirmwareCompatibilityValidator`, `ServicingPreflightGuard`, `DriverInspectionAnalyzer`, `ManufacturerModuleRegistry`, `MobileDeviceClassifier`, `UsbIdParser`, `AdbParser`, `FastbootParser`, `WindowStateCoordinator`.
   - **ViewModels**: `MainViewModel`, `DashboardViewModel`, `DiagnosticsViewModel`, `AdbWorkspaceViewModel`, `FastbootWorkspaceViewModel`, `DeviceManagerViewModel`, `DriversViewModel`, `BrandWorkspaceViewModel`, `LogsViewModel`, `SettingsViewModel`, `AboutViewModel`, `ProtocolWorkspaceViewModel`, `ConfigurationViewModel`.

2. **`KDBMobileTool.Infrastructure`** (`net8.0`)
   - **Manufacturers**: `ManufacturerModuleBase` and 13 dedicated `IManufacturerModule` implementations (`Xiaomi`, `Samsung`, `Huawei`, `OPPO`, `Vivo`, `LG`, `Nokia`, `Lenovo`, `Tecno`, `Infinix`, `Motorola`, `Apple`, `Universal`).
   - **Execution**: `AsyncProcessRunner` (`ProcessStartInfo.ArgumentList`, concurrent stdout/stderr draining, timeout & cancellation tree-kill).
   - **Android**: `PlatformToolsLocator` (4-tier discovery for `adb.exe`/`fastboot.exe`), `AdbService` (allowlisted read-only ADB commands), `FastbootService` (allowlisted read-only Fastboot commands).
   - **Firmware**: `FirmwarePackageInspector` (offline, streaming, read-only parser for Fastboot ZIP, OTA ZIP, Samsung TAR.MD5, Qualcomm XML, and MediaTek Scatter with ZIP Slip, duplicate/conflict detection, fingerprint/patch extraction, and XXE protections).
   - **USB & Drivers**: `WindowsUsbDeviceDetector`, `WmiSerialPortDetector`, and `WindowsDriverInspectionService` using `System.Management` (`Win32_PnPEntity`, `Win32_PnPSignedDriver`, and `__InstanceCreationEvent` / `__InstanceDeletionEvent` watchers).
   - **Logging**: `FileAppLogger` writing structured daily log files to `%LOCALAPPDATA%\KDBMobileTool\Logs` and maintaining an in-memory buffer.
   - **Configuration & Persistence**: `JsonSettingsService` (atomic JSON persistence at `%LOCALAPPDATA%\KDBMobileTool\settings.json`), `JsonDiagnosticHistoryService` (atomic sanitized session history at `%LOCALAPPDATA%\KDBMobileTool\diagnostic-history.json`), and `JsonServicingAuditLogger` (atomic sanitized preflight audit at `%LOCALAPPDATA%\KDBMobileTool\servicing-audit.json`).

3. **`KDBMobileTool.App`** (`net8.0-windows`, WPF)
   - Composition root (`App.xaml.cs`) configuring `Microsoft.Extensions.DependencyInjection` and global exception logging.
   - `WpfDispatcherService` marshaling background events onto the WPF UI thread.
   - `MainWindow` and modular Views (`DashboardView`, `DiagnosticsView`, `AdbWorkspaceView`, `FastbootWorkspaceView`, `DeviceManagerView`, `DriversView`, `BrandWorkspaceView`, `ConfigurationView`, `LogsView`, `SettingsView`, `AboutView`).

4. **`KDBMobileTool.Tests`** (`net8.0`)
   - xUnit test suite testing ViewModels, navigation, USB event synchronization, error handling, and logging using deterministic fakes.
