using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Manufacturers;

public sealed class LgManufacturerModule : ManufacturerModuleBase
{
    public LgManufacturerModule() : base(
        brandId: "lg",
        displayName: "LG",
        supportedDeviceFamilies: ["LG Android Smartphones & Tablets"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.FuturePhase, "Model-dependent bootloader support planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("LG"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized LG KDZ/LAF firmware workflows.")
        ],
        vendorIds: ["1004"],
        keywords: ["LG Electronics", "LGE"])
    { }
}

public sealed class NokiaManufacturerModule : ManufacturerModuleBase
{
    public NokiaManufacturerModule() : base(
        brandId: "nokia",
        displayName: "Nokia",
        supportedDeviceFamilies: ["Nokia / HMD Global Android"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.ReadOnly, "Read-only bootloader variable inspection.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Nokia"),
            ReadAdbPropertiesCapability(),
            ReadFastbootVarsCapability(),
            FutureFirmwareFlashCapability("Authorized Nokia/HMD Fastboot firmware flashing.")
        ],
        vendorIds: ["0421", "2E04"],
        keywords: ["Nokia", "HMD"])
    { }
}

public sealed class LenovoManufacturerModule : ManufacturerModuleBase
{
    public LenovoManufacturerModule() : base(
        brandId: "lenovo",
        displayName: "Lenovo",
        supportedDeviceFamilies: ["Lenovo Android Phones & Tablets"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.ReadOnly, "Read-only bootloader variable inspection."),
            new(ServicingProtocol.QualcommEdl, "Qualcomm EDL", ProtocolSupportLevel.FuturePhase, "Planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Lenovo"),
            ReadAdbPropertiesCapability(),
            ReadFastbootVarsCapability(),
            FutureFirmwareFlashCapability("Authorized Lenovo tablet/phone firmware flashing.")
        ],
        vendorIds: ["17EF"],
        keywords: ["Lenovo"])
    { }
}

public sealed class TecnoManufacturerModule : ManufacturerModuleBase
{
    public TecnoManufacturerModule() : base(
        brandId: "tecno",
        displayName: "Tecno",
        supportedDeviceFamilies: ["Tecno Mobile (HiOS / Android)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.MediaTekPreloader, "MediaTek Preloader/BROM", ProtocolSupportLevel.FuturePhase, "USB detection active; scatter flashing planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Tecno"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized MediaTek scatter firmware flashing for Tecno.")
        ],
        keywords: ["Tecno"])
    { }
}

public sealed class InfinixManufacturerModule : ManufacturerModuleBase
{
    public InfinixManufacturerModule() : base(
        brandId: "infinix",
        displayName: "Infinix",
        supportedDeviceFamilies: ["Infinix Mobile (XOS / Android)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.MediaTekPreloader, "MediaTek Preloader/BROM", ProtocolSupportLevel.FuturePhase, "USB detection active; scatter flashing planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Infinix"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized MediaTek scatter firmware flashing for Infinix.")
        ],
        keywords: ["Infinix"])
    { }
}

public sealed class MotorolaManufacturerModule : ManufacturerModuleBase
{
    public MotorolaManufacturerModule() : base(
        brandId: "motorola",
        displayName: "Motorola",
        supportedDeviceFamilies: ["Motorola Edge / Moto G / Razr (Android)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.ReadOnly, "Read-only bootloader variable inspection.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Motorola"),
            ReadAdbPropertiesCapability(),
            ReadFastbootVarsCapability(),
            FutureFirmwareFlashCapability("Authorized Motorola Fastboot XML firmware flashing.")
        ],
        vendorIds: ["22B8"],
        keywords: ["Motorola", "Moto "])
    { }
}
