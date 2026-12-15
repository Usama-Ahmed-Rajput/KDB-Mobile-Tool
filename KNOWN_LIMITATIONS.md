# Known Limitations — Phase 3.5

1. **No Physical Hardware Verification**: Automated tests use deterministic mocks and fakes because physical Android/iOS handsets were not attached during automated verification.
2. **Low-Level Boot Protocols Remain Read-Only**: Qualcomm EDL (Firehose), MediaTek BROM/Preloader (DA/SLA/DAA), and Samsung Download Mode (Odin/Loke) are detected read-only at the Windows USB/COM layer; active protocol handshakes and firmware flashing belong to later milestones/phases.
3. **WMI Enumeration Latency**: `Win32_PnPEntity` queries and `ManagementEventWatcher` (`WITHIN 1`) have ~1 second polling granularity for arrival/removal events, which may miss ultra-short transient Preloader windows without dedicated hardware testing.
4. **Windows-Only Runtime**: `WindowsUsbDeviceDetector`, `WmiSerialPortDetector`, `WindowsDriverInspectionService`, and `KDBMobileTool.App` require Windows (`net8.0-windows` / `System.Management`).
5. **External Platform-Tools Required for ADB/Fastboot**: `adb.exe` and `fastboot.exe` are not bundled; technicians must configure them in Settings or install Android Platform-Tools.
