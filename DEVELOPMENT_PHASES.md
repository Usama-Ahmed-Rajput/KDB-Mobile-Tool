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

## Phase 2.2+ — ADB & Fastboot Integration (Planned, Not Started)
- Planned Deliverables:
  - Managed ADB/Fastboot transport integration using configured tool binaries.
  - Device authorization state and basic read-only device diagnostics.
  - Subject to explicit approval before starting.
