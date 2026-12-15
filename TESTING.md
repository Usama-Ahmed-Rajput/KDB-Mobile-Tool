# Testing — Phase 1

## Automated Unit Tests (`KDBMobileTool.Tests`)
Run with:
```powershell
dotnet test KDBMobileTool.sln
```

### Covered Scenarios
- Empty USB device list state (`DeviceManagerViewModel.IsEmpty`).
- USB enumeration error handling (`DeviceManagerViewModel.HasError`, `ErrorMessage`).
- Real-time USB arrival and removal event propagation to `MainViewModel` and `DeviceManagerViewModel`.
- Multiple connected device records and removal of a specific device.
- Device disconnection occurring mid-scan (preventing stale re-insertion).
- Sidebar and header navigation across all 5 sections.
- Structured logging to memory and disk (`FileAppLogger`).
- USB VID/PID parsing and `"Unknown"` normalization (`UsbIdParser`).
- JSON settings persistence, missing/corrupt file fallback, atomic save, and executable path validation (`SettingsPersistenceTests`).
- Asynchronous process execution, stdout/stderr capture, non-zero exit codes, missing executables, timeout, cancellation, and large stdout without deadlock (`AsyncProcessRunnerTests`).
- Platform-Tools executable discovery priority order (`PlatformToolsLocatorTests`).
- ADB version parsing, `adb devices -l` states (`device`, `unauthorized`, `offline`, `recovery`, `sideload`), duplicate serials, disconnect mid-query, `getprop` enrichment, timeout/cancellation, and Stop Server confirmation (`AdbServiceTests`).
- Fastboot version & `devices` parsing, `getvar` stdout/stderr parsing, bootloader variables, missing executable, non-zero exit, timeout, cancellation, disconnect mid-query, duplicate serials, and `FastbootWorkspaceViewModel` (`FastbootServiceTests`).
- Unified USB + ADB + Fastboot correlation, MTP/ADB/Unauthorized/Fastboot/USB mode transitions, multi-device, duplicate suppression, stale cleanup, mid-refresh disconnect, concurrent refresh prevention, cancellation, disposal, and stable selection (`UnifiedDeviceMonitorServiceTests`).
- Windows driver inspection: healthy/signed drivers, Code 28/10/31/39/22 PnP error mapping, OEM VID identification, unknown USB filtering, WMI exceptions, cancellation, multi-device, and `UnifiedDeviceMonitorService` driver-health correlation (`DriverInspectionTests`).
- Modular manufacturer architecture: all 13 DI module registrations, registry lookup, unknown OEM fallback to Universal, Apple/Android protocol separation, connection-mode capability filtering, Samsung Download Mode vs Fastboot separation, and `BrandWorkspaceViewModel` dynamic updates (`ManufacturerModuleTests`).
- End-to-end Phase 2 integration: full DI resolution & disposal, navigation across all 10 sections and 13 brands, and USB arrival/removal propagation through `UnifiedDeviceMonitorService` to `MainViewModel` and `BrandWorkspaceViewModel` (`Phase2IntegrationTests`).
- Phase 3.1 diagnostics & correlation: Samsung Download Mode, Qualcomm EDL, MediaTek BROM/Preloader classification, COM port extraction/correlation, ADB chipset property parsing, sanitized JSON/Markdown diagnostic report export, and cancellation/error handling (`Phase3Milestone1Tests`).
- Phase 3.2 device intelligence & diagnostics: confidence scoring (`Confirmed`, `HighConfidence`, `Partial`, `Unknown`), detected-vs-inferred provenance, metadata conflict detection, missing fields, unauthorized ADB & missing-driver recommendations, Fastboot-only & Apple separation, cancellation, and DI resolution (`Phase3Milestone2Tests`).
- Phase 3.3 technician diagnostics & history: diagnostic rule evaluation, health classification (`Healthy`, `Warning`, `Critical`, `Disconnected`), concurrent scan prevention, cancellation, sanitized `JsonDiagnosticHistoryService` persistence & corrupt-JSON recovery, session report export, and `DiagnosticsViewModel` state/filter transitions (`Phase3Milestone3Tests`).
- Phase 3.4 offline firmware inspection & compatibility: Fastboot ZIP, OTA ZIP, Samsung TAR.MD5, Qualcomm XML, MediaTek scatter, corrupt/malformed archive & XML handling, ZIP Slip protection, oversized archive rejection, cancellation, unsupported formats, exact/warning/incompatible/insufficient-data verdicts, manufacturer-only rejection, DI, and `BrandWorkspaceViewModel` (`Phase3Milestone4Tests`).
- Phase 3.5 advanced firmware intelligence: OTA fingerprint/Android/patch/region extraction, `FieldOrigins` provenance, conflicting/incomplete package detection, compatibility match scoring, region/conflict validation, sanitized firmware report export, and DI/ViewModel transitions (`Phase3Milestone5Tests`).
- Phase 3.6 servicing preflight guardrails: device identity lock, driver health gate, ADB authorization gate, firmware compatibility gate, read-only phase-boundary enforcement, atomic/sanitized `JsonServicingAuditLogger` & corrupt-JSON recovery, cancellation, DI, and `BrandWorkspaceViewModel.RunPreflightCheckCommand` (`Phase3Milestone6Tests`).

## Physical Hardware Verification Checklist
- **Not performed** in this environment unless explicitly noted with attached physical Android/iOS hardware.
- WMI enumeration, COM port correlation, and hot-plug events are verified via architecture and unit-tested orchestration; physical handset verification should validate:
  1. Samsung device in MTP/ADB and Download Mode (`VID 04E8`, `PID 685D`, `SAMSUNG Mobile USB Modem` COM port).
  2. Qualcomm device in ADB (`ro.board.platform`) and EDL (`VID 05C6`, `PID 9008`, `QDLoader 9008` COM port).
  3. MediaTek device in ADB (`ro.hardware`) and Preloader/BROM (`VID 0E8D`, `PID 2000/0003`).
  4. Exporting `.md` and `.json` diagnostic reports for a live connected handset.
