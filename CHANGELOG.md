# Changelog

## [1.0.2-phase3.6] — 2026-12-15
### Added
- Added `ServicingPreflightModels`, `IServicingPreflightGuard`, `ServicingPreflightGuard`, `IServicingAuditLogger`, `InMemoryServicingAuditFallback`, and `JsonServicingAuditLogger`.
- Enforced 5 deterministic preflight gates (`GATE-DEV`, `GATE-DRV`, `GATE-ADB`, `GATE-FW`, `GATE-AUTH`) blocking all write/flash operations in Phase 3.6 and logging sanitized audit entries.
- Integrated `RunPreflightCheckCommand` and `PreflightSummaryText` into `BrandWorkspaceViewModel` and `BrandWorkspaceView.xaml`.
- Added unit and DI tests (`Phase3Milestone6Tests`).

## [1.0.2-phase3.5] — 2026-12-15
### Added
- Extended `FirmwarePackageMetadata` and `FirmwarePackageInspector` with Android version, security patch level, build fingerprint, build number, region, `DetectedImages`, `FieldOrigins` provenance, and duplicate/conflict/incomplete package checks.
- Extended `FirmwareCompatibilityValidator` with `MatchScore` (`0..100`), region checking, and `ConflictingProperties` handling.
- Integrated firmware analysis & compatibility into `DiagnosticReportService` JSON/Markdown exports and `BrandWorkspaceView.xaml`.
- Added unit and DI tests (`Phase3Milestone5Tests`).

## [1.0.2-phase3.4] — 2026-12-15
### Added
- Added `FirmwareModels`, `IFirmwarePackageInspector`, `FirmwarePackageInspector`, `IFirmwareCompatibilityValidator`, and `FirmwareCompatibilityValidator` for offline, read-only firmware metadata inspection and device compatibility validation.
- Upgraded `BrandWorkspaceViewModel` and `BrandWorkspaceView.xaml` with package inspection, integrity status, and compatibility verdict display (flashing remains disabled).
- Added unit and DI tests (`Phase3Milestone4Tests`).

## [1.0.2-phase3.3] — 2026-12-15
### Added
- Added `AdvancedDiagnosticModels`, `IDiagnosticRuleEngine`, `DiagnosticRuleEngine`, `IDiagnosticHistoryService`, and `JsonDiagnosticHistoryService` with atomic, sanitized local history persistence.
- Added dedicated `DiagnosticsView` & `DiagnosticsViewModel` in the secondary navigation bar with severity filtering, evidence inspector, recommendations, history search, and cancellation.
- Extended `DiagnosticReportService` to export detailed `DiagnosticSessionSummary` findings in JSON and Markdown reports.
- Added unit and DI tests (`Phase3Milestone3Tests`).

## [1.0.2-phase3.2] — 2026-12-15
### Added
- Added `DeviceIntelligenceModels`, `IDeviceIntelligenceService`, and `DeviceIntelligenceService` for confidence-based identification, hardware provenance (`Detected` vs `Inferred`), conflict detection, and modular read-only diagnostic recommendations.
- Integrated Device Intelligence & Hardware Provenance panels into `DashboardView`, `DeviceManagerView`, and `BrandWorkspaceView`.
- Added unit and DI tests (`Phase3Milestone2Tests`).

## [1.0.2-phase3.1] — 2026-12-15
### Added
- Extended `UnifiedConnectionMode` (`SamsungDownloadMode`, `QualcommEdl`, `MediaTekBrom`) and added `DeviceChipsetInfo` + `SerialPortInfo` correlation.
- Added `ISerialPortDetector`, `WmiSerialPortDetector`, and `SerialPortAnalyzer` (read-only COM port enumeration).
- Extended `AdbService` read-only allowlist with `ro.board.platform`, `ro.hardware`, and `ro.boot.hardware`.
- Added `DiagnosticReport`, `IDiagnosticReportService`, and `DiagnosticReportService` with sanitized JSON and Markdown/TXT export in `DashboardView`, `DeviceManagerView`, and `BrandWorkspaceView`.
- Added unit tests (`Phase3Milestone1Tests`).

## [1.0.2-phase2.7] — 2026-12-15
### Added & Fixed
- Cross-layer integration and security audit across Settings, ProcessRunner, ADB, Fastboot, UnifiedDeviceMonitor, DriverInspection, and 13 Manufacturer Modules.
- Removed stale `Phase 1.x` module status labels from `MainViewModel` and updated `Settings` status to `Active (Persistent)`.
- Updated `BrandWorkspace` status/description to reflect active read-only module state.
- Added `Phase2IntegrationTests` covering full DI resolution, navigation across all 10 sections and 13 brands, and end-to-end device arrival/removal.

## [1.0.2-phase2.6] — 2026-12-15
### Added
- `ManufacturerModels`, `IManufacturerModule`, `IManufacturerModuleRegistry`, and `ManufacturerModuleRegistry`.
- 13 dedicated manufacturer modules (`Xiaomi`, `Samsung`, `Huawei`, `OPPO`, `Vivo`, `LG`, `Nokia`, `Lenovo`, `Tecno`, `Infinix`, `Motorola`, `Apple`, `Universal`) with `Supported`, `ReadOnly`, `FuturePhase`, and `Unsupported` protocol descriptors.
- Upgraded `BrandWorkspaceViewModel` & `BrandWorkspaceView` with protocol compatibility matrix, read-only diagnostics execution, disabled future-phase explanations, and live connected-device matching.
- Unit tests (`ManufacturerModuleTests`).

## [1.0.2-phase2.5] — 2026-12-15
### Added
- `DriverModels`, `IDriverInspectionService`, `DriverInspectionAnalyzer`, and `WindowsDriverInspectionService` querying `Win32_PnPEntity` and `Win32_PnPSignedDriver` asynchronously.
- PnP error-code mapping (`Code 28`, `10`, `31`, `39`, `22`), verified OEM identification, and non-intrusive technician guidance.
- Upgraded `DriversView` & `DriversViewModel` with health counters, Copy Hardware ID, Export Diagnostic Report, and signature/guidance details.
- Integrated `DriverInfo` / `DriverHealthDisplay` into `UnifiedDeviceMonitorService`, `DashboardView`, and `DeviceManagerView`.
- Unit tests (`DriverInspectionTests`).

## [1.0.2-phase2.4] — 2026-12-15
### Added
- `UnifiedDeviceInfo` & `UnifiedConnectionMode` correlating Windows USB PnP, ADB, and Fastboot data.
- `IUnifiedDeviceMonitorService` & `UnifiedDeviceMonitorService` with debounced USB triggers, `SemaphoreSlim` single-flight refresh, mode-transition correlation, and stale cleanup.
- Unified 8-column device tables in `DashboardView` and `DeviceManagerView`, plus unified bottom target-device selector in `MainWindow`.
- Unit tests (`UnifiedDeviceMonitorServiceTests`) covering all 13 monitoring, transition, concurrency, and selection scenarios.

## [1.0.2-phase2.3] — 2026-12-15
### Added
- `FastbootModels`, `FastbootParser`, and `FastbootService` executing strictly read-only allowlisted Fastboot commands (`--version`, `devices`, `getvar product/unlocked/current-slot/slot-count/version-bootloader`) with `stdout`/`stderr` parsing.
- `FastbootWorkspaceViewModel` & `FastbootWorkspaceView` with Fastboot status, device table, bootloader unlock/slot/version inspection, Refresh Devices, and Read Device Information.
- Unit tests (`FastbootServiceTests`) covering all Fastboot parsing, error, timeout, cancellation, and ViewModel flows.

## [1.0.2-phase2.2] — 2026-12-14
### Added
- `PlatformToolsLocator` for 4-tier `adb.exe` / `fastboot.exe` discovery without silent downloads.
- `AdbService` & `AdbParser` implementing strictly allowlisted read-only ADB commands (`version`, `start-server`, `kill-server`, `devices -l`, `get-serialno`, `shell getprop` for manufacturer/model/codename/release/sdk).
- `AdbWorkspaceViewModel` & `AdbWorkspaceView` with live device table, authorization state display, and server start/stop with `IConfirmationService`.
- Comprehensive mocked unit tests (`PlatformToolsLocatorTests`, `AdbServiceTests`).

## [1.0.2-phase2.1] — 2026-12-14
### Added
- `JsonSettingsService` with atomic JSON writes at `%LOCALAPPDATA%\KDBMobileTool\settings.json` and safe fallback on missing/corrupt files.
- `IProcessRunner` / `ProcessExecutionOptions` / `ProcessExecutionResult` and `AsyncProcessRunner` (no shell, `ArgumentList`, concurrent stdout/stderr capture, timeout/cancellation process-tree termination).
- Updated `SettingsView` & `SettingsViewModel` with `adb.exe` / `fastboot.exe` path configuration, Browse/Clear actions, and path validation.
- Unit tests for settings persistence and process runner (`SettingsPersistenceTests`, `AsyncProcessRunnerTests`).

## [1.0.0-phase1] — 2026-12-14
### Added
- Initial `KDBMobileTool.sln` with `Core`, `Infrastructure`, `App` (WPF), and `Tests` (xUnit) projects on `.NET 8.0`.
- Dark charcoal & forest-green desktop UI with Sidebar navigation (`Dashboard`, `Device Manager`, `Logs`, `Settings`, `About`) and Top Header.
- Windows WMI USB device enumeration and real-time arrival/removal monitoring (`WindowsUsbDeviceDetector`).
- Thread-safe `DeviceManagerService` with cancellation and mid-scan disconnection protection.
- Structured file and in-memory logger (`FileAppLogger`).
- Standby `IAdbService` and `IFastbootService` boundaries for Phase 2.
- Unit tests and Phase 1 documentation suite.
