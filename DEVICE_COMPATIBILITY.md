# Device Compatibility — Phase 1

## USB Enumeration Scope
In Phase 1, **KDB MOBILE TOOL** enumerates USB devices directly from Windows Plug and Play (`Win32_PnPEntity` where `PNPDeviceID LIKE 'USB%'`).

- **What is displayed**: Only attributes actually reported by Windows (Device Name, Manufacturer, Hardware ID, PNP Class, Service, Status, VID/PID when present in the PnP identifier, and detection timestamp).
- **Missing attributes**: Any unavailable attribute is displayed as `"Unknown"` rather than guessed.
- **No false classification**: Phase 1 does not assume every connected USB device is an Android or iOS handset.
- **Generic hubs/controllers**: Excluded by default for clarity; can be toggled in **Settings -> Include generic USB hubs and host controllers**.

## Protocol Support
- **ADB**: Standby (Phase 2).
- **Fastboot**: Standby (Phase 2).
- **iOS / Vendor Protocols**: Not implemented in Phase 1.
