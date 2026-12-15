# Development Phases

## Phase 1 — Windows Desktop Foundation & USB Device Detection (Current)
- Status: **Implemented**
- Deliverables:
  - `.NET 8.0` WPF desktop application (`KDBMobileTool.App`).
  - Dark charcoal & forest-green technical UI with Sidebar (`Dashboard`, `Device Manager`, `Logs`, `Settings`, `About`) and Top Header.
  - Real Windows USB enumeration and hot-plug monitoring via WMI.
  - Structured logging and Logs viewer.
  - Prepared `IAdbService` and `IFastbootService` interfaces (standby stubs).
  - Unit tests and documentation.

## Phase 2.1 — Configuration Persistence & Process Runner Foundation (Current)
- Status: **Implemented**
- Deliverables:
  - `JsonSettingsService` persisting user settings atomically to `%LOCALAPPDATA%\KDBMobileTool\settings.json` with corrupt-JSON and I/O-error protection.
  - `IProcessRunner` / `AsyncProcessRunner` with `ArgumentList` execution, separate stdout/stderr capture, timeout/cancellation tree-kill, and deadlock-free stream draining.
  - Updated `SettingsView` with ADB/Fastboot executable path fields, Browse/Clear controls, and path validation.

## Phase 2.2 — Real ADB Service & Android Device Detection (Current)
- Status: **Implemented**
- Deliverables:
  - `PlatformToolsLocator` discovering `adb.exe` across Settings -> `Tools\platform-tools\` -> `PATH` -> `%LOCALAPPDATA%\Android\Sdk\platform-tools\`.
  - `AdbService` & `AdbParser` executing strictly allowlisted read-only commands (`version`, `start-server`, `kill-server`, `devices -l`, `get-serialno`, `shell getprop` for 5 read-only properties).
  - `AdbWorkspaceViewModel` & `AdbWorkspaceView` with server start/stop (with confirmation), device list, authorization status, and device details.

## Phase 2.3 — Real Fastboot Service & Bootloader Detection (Current)
- Status: **Implemented**
- Deliverables:
  - `FastbootService` & `FastbootParser` executing strictly allowlisted read-only commands (`--version`, `devices`, `getvar product/unlocked/current-slot/slot-count/version-bootloader`) with both `stdout` and `stderr` parsing.
  - `FastbootWorkspaceViewModel` & `FastbootWorkspaceView` displaying executable/version status, connected device list, bootloader unlock state, slot info, and Read Device Information.

## Phase 2.4 — Unified Device Information & Event-Driven Monitoring (Current)
- Status: **Implemented**
- Deliverables:
  - `UnifiedDeviceInfo` & `UnifiedConnectionMode` (`UsbMtp`, `Adb`, `AdbUnauthorized`, `AdbOffline`, `Fastboot`, `Recovery`, `Sideload`, `Disconnected`, `Unknown`).
  - `UnifiedDeviceMonitorService` subscribing to USB arrival/removal events with 350ms debounce, `SemaphoreSlim` single-flight refresh, stale record cleanup, and conditional ADB auth-watch.
  - Integrated into `MainViewModel`, `DashboardViewModel`, and `DeviceManagerViewModel` with unified 8-column device tables.

## Phase 2.5 — Windows Driver Inspection & Diagnostics System (Current)
- Status: **Implemented**
- Deliverables:
  - `DriverModels` (`DriverInfo`, `DriverStatus`, `DriverInspectionResult`, `DriverHealthStatus`, `DriverGuidanceInfo`) and `IDriverInspectionService`.
  - `WindowsDriverInspectionService` & `DriverInspectionAnalyzer` querying `Win32_PnPEntity` and `Win32_PnPSignedDriver` asynchronously, mapping PnP error codes (`0`, `28`, `10`, `31`, `39`, `22`), and identifying mobile OEMs from verified VIDs.
  - Upgraded `DriversView` & `DriversViewModel` with summary counters, Copy Hardware ID, Export Diagnostic Report, and technician driver guidance.
  - Integrated driver health into `UnifiedDeviceMonitorService` (`DriverHealthDisplay`).

## Phase 2.6 — Modular Manufacturer Extension Architecture (Current)
- Status: **Implemented**
- Deliverables:
  - `IManufacturerModule`, `IManufacturerModuleRegistry`, `ManufacturerModuleRegistry`, `ManufacturerCapability`, and `ProtocolSupportLevel` (`Supported`, `ReadOnly`, `FuturePhase`, `Unsupported`).
  - 13 modular manufacturer implementations (`Xiaomi`, `Samsung`, `Huawei`, `OPPO`, `Vivo`, `LG`, `Nokia`, `Lenovo`, `Tecno`, `Infinix`, `Motorola`, `Apple`, `Universal`) with strict Apple/Android separation.
  - Upgraded `BrandWorkspaceView` & `BrandWorkspaceViewModel` displaying dynamic protocol compatibility, available read-only diagnostics, disabled future/unsupported capabilities, and connected-device matching.

## Phase 2.7 — Final Stabilization, Integration Testing & Release Readiness (Current)
- Status: **Implemented**
- Deliverables:
  - Cross-layer integration and security audit (no shell execution, allowlisted read-only ADB/Fastboot commands, clean DI disposal).
  - Normalized module status indicators in `MainViewModel` and `BrandWorkspaceViewModel` (removed stale Phase 1.x labels).
  - Added end-to-end `Phase2IntegrationTests` covering full DI container resolution, all 10 navigation sections, all 13 manufacturer modules, and device arrival/removal propagation.
  - Updated documentation and verified UI workspaces via screenshots.

## Phase 3.1 — Extended Connection Modes, Chipset Identification & Diagnostic Reports (Current)
- Status: **Implemented** (Milestone 3.1 only)
- Deliverables:
  - Extended `UnifiedConnectionMode` with `SamsungDownloadMode`, `QualcommEdl`, and `MediaTekBrom`.
  - Added `DeviceChipsetInfo`, `SerialPortInfo`, `ISerialPortDetector`, `WmiSerialPortDetector`, and `SerialPortAnalyzer` for read-only COM port enumeration and USB correlation.
  - Added read-only ADB chipset property queries (`ro.board.platform`, `ro.hardware`, `ro.boot.hardware`).
  - Implemented `DiagnosticReport`, `IDiagnosticReportService`, and `DiagnosticReportService` supporting sanitized JSON and Markdown/TXT export.
  - Integrated Chipset, COM Port, and Export Report controls into `DashboardView`, `DeviceManagerView`, and `BrandWorkspaceView`.

## Phase 3.2 — Advanced Device Intelligence & Hardware Diagnostics (Current)
- Status: **Implemented** (Phase 3.2 only)
- Deliverables:
  - Added `DeviceIntelligenceModels` (`IdentificationConfidence`, `PropertyOrigin`, `HardwareFieldValue`, `HardwareIntelligenceProfile`, `DiagnosticCheckItem`, `DeviceIntelligenceResult`) and `IDeviceIntelligenceService`.
  - Implemented `DeviceIntelligenceService` with confidence scoring (`Confirmed`, `HighConfidence`, `Partial`, `Unknown`), explicit detected-vs-inferred provenance, metadata conflict detection, missing-field tracking, and actionable technician recommendations.
  - Integrated Device Intelligence & Hardware Diagnostics panels into `DashboardView`, `DeviceManagerView`, and `BrandWorkspaceView`.

## Phase 3.3 — Advanced Device Diagnostics, Live Monitoring & Technician Workflows (Current)
- Status: **Implemented** (Phase 3.3 only)
- Deliverables:
  - Implemented `DiagnosticRuleEngine` with unique check IDs (`USB-*`, `ADB-*`, `FB-*`, `DRV-*`, `COM-*`, `CHIP-*`, `META-*`, `OEM-*`), 4 severity levels, single-flight concurrency protection, and OEM-aware recommendations.
  - Implemented `JsonDiagnosticHistoryService` for sanitized, atomic local persistence of diagnostic sessions (`%LOCALAPPDATA%\KDBMobileTool\diagnostic-history.json`).
  - Added dedicated `DiagnosticsView` & `DiagnosticsViewModel` with severity filtering, result evidence inspector, recommendations, history browsing/search, cancellation, and integrated JSON/Markdown report export.

## Phase 3.4 — Offline Firmware Package Inspection & Device Compatibility Validation (Current)
- Status: **Implemented** (Phase 3.4 only)
- Deliverables:
  - Added `FirmwareModels` (`FirmwarePackageFormat`, `FirmwarePackageMetadata`, `FirmwareValidationIssue`, `CompatibilityVerdict`, `CompatibilityCheckResult`), `IFirmwarePackageInspector`, and `IFirmwareCompatibilityValidator`.
  - Implemented streaming, read-only `FirmwarePackageInspector` for Android Fastboot ZIP (`android-info.txt`), Android OTA ZIP (`payload_properties.txt` / metadata), Samsung `.tar.md5` (TAR header + MD5 verification), Qualcomm XML (`rawprogram*.xml` / `patch*.xml`), and MediaTek `scatter.txt`, with ZIP Slip, size/entry-count, and XXE protections.
  - Implemented `FirmwareCompatibilityValidator` enforcing exact/partial/mismatch/insufficient-data verdicts and rejecting manufacturer-only matching.
  - Upgraded `BrandWorkspaceViewModel` and `BrandWorkspaceView.xaml` with offline firmware inspection & compatibility validation while keeping firmware flashing disabled.

## Phase 3.5 — Advanced Firmware Intelligence, Package Analysis & Servicing Readiness (Current)
- Status: **Implemented** (Phase 3.5 only)
- Deliverables:
  - Extended `FirmwarePackageMetadata` with `AndroidVersion`, `SecurityPatchLevel`, `BuildFingerprint`, `BuildNumber`, `Region`, `DetectedImages`, `EntryCount`, and per-field `FieldOrigins` (`Detected`, `Inferred`, `Unavailable`).
  - Enhanced `FirmwarePackageInspector` with OTA fingerprint parsing, duplicate archive entry detection, conflicting metadata detection, and incomplete package warnings.
  - Enhanced `FirmwareCompatibilityValidator` with deterministic `MatchScore` (`0..100`), region comparison, and `ConflictingProperties` downgrade handling.
  - Integrated sanitized firmware analysis and compatibility results into `DiagnosticReportService` JSON/Markdown exports and upgraded `BrandWorkspaceView`.

## Phase 3.6 — Authorized Servicing Preflight Guardrails & Audit Pipeline (Current)
- Status: **Implemented** (Phase 3.6 only)
- Deliverables:
  - Added `ServicingPreflightModels` (`PreflightGateStatus`, `PreflightGateCheck`, `ServicingPreflightRequest`, `ServicingPreflightResult`, `ServicingAuditEntry`), `IServicingPreflightGuard`, and `IServicingAuditLogger`.
  - Implemented `ServicingPreflightGuard` enforcing 5 deterministic gates (`GATE-DEV` identity lock, `GATE-DRV` driver health, `GATE-ADB` transport authorization, `GATE-FW` firmware compatibility, `GATE-AUTH` read-only phase boundary).
  - Implemented `JsonServicingAuditLogger` with atomic JSON persistence (`%LOCALAPPDATA%\KDBMobileTool\servicing-audit.json`), corrupt-JSON recovery, and sensitive-data sanitization.
  - Integrated `RunPreflightCheckCommand` and preflight summary into `BrandWorkspaceViewModel` and `BrandWorkspaceView.xaml`.
