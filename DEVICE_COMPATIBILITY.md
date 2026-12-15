# Device Compatibility — Phase 3.6 Servicing Preflight Guardrails

## USB Enumeration Scope
**KDB MOBILE TOOL** enumerates USB devices directly from Windows Plug and Play (`Win32_PnPEntity` where `PNPDeviceID LIKE 'USB%'`) and filters for verified mobile servicing interfaces via `MobileDeviceClassifier`.

- **What is displayed**: Only attributes actually reported by Windows (Device Name, Manufacturer, Hardware ID, PNP Class, Service, Status, VID/PID when present in the PnP identifier, and detection timestamp).
- **Missing attributes**: Any unavailable attribute is displayed as `"Unknown"` rather than guessed.
- **No false classification**: Phase 1 does not assume every connected USB device is an Android or iOS handset.
- **Generic hubs/controllers**: Excluded by default for clarity; can be toggled in **Settings -> Include generic USB hubs and host controllers**.

## Protocol Support
- **ADB**: Read-only detection & property inspection active (Phase 2.2).
- **Fastboot**: Read-only bootloader detection & `getvar` inspection active (Phase 2.3).
- **Driver Inspection**: Read-only Windows PnP & signed-driver health active (Phase 2.5).
- **Manufacturer Modules (Phase 2.6)**:
  - **Universal / Xiaomi / Nokia / Lenovo / Motorola**: Read-only ADB & Fastboot diagnostics, USB/Driver health.
  - **Samsung / Huawei / OPPO / Vivo / LG / Tecno / Infinix**: Read-only ADB diagnostics & USB/Driver health; OEM-specific protocols (Download Mode, EDL, BROM) marked `FuturePhase` (Samsung consumer Fastboot marked `Unsupported`).
  - **Apple**: USB PnP & Apple Mobile Device driver inspection; Android ADB/Fastboot explicitly marked `Unsupported`.
