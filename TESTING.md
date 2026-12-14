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

## Physical Hardware Testing
- **Not performed** in this environment unless explicitly noted with attached physical Android/iOS hardware.
- WMI enumeration and hot-plug events are verified via architecture and unit-tested orchestration; physical handset plug/unplug testing should be performed on a technician workstation with target USB devices.
