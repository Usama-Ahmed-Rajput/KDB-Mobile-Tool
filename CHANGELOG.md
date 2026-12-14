# Changelog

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
