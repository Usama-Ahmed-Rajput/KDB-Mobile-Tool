# Known Limitations — Phase 1

1. **No Physical Hardware Verification**: Automated tests use `FakeUsbDeviceDetector` because physical mobile devices were not attached during automated verification.
2. **ADB & Fastboot Are Standby Stubs**: `StubAdbService` and `StubFastbootService` report `"Standby (Phase 2)"` and do not execute `adb` or `fastboot` binaries.
3. **WMI Enumeration Latency**: `Win32_PnPEntity` queries and `ManagementEventWatcher` (`WITHIN 1`) have ~1 second polling granularity for arrival/removal events.
4. **Windows-Only Runtime**: `WindowsUsbDeviceDetector` and `KDBMobileTool.App` require Windows (`net8.0-windows` / `System.Management`).
5. **In-Memory Settings**: Settings toggles (`AutoRefreshOnUsbChange`, `IncludeGenericUsbControllers`) apply to the active session and are not yet persisted to a JSON config file.
