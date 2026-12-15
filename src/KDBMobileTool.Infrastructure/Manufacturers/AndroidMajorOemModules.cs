using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Manufacturers;

public sealed class XiaomiManufacturerModule : ManufacturerModuleBase
{
    public XiaomiManufacturerModule() : base(
        brandId: "xiaomi",
        displayName: "Xiaomi",
        supportedDeviceFamilies: ["Xiaomi", "Redmi", "POCO (Android / HyperOS / MIUI)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.ReadOnly, "Read-only bootloader variable inspection."),
            new(ServicingProtocol.QualcommEdl, "Qualcomm EDL (9008)", ProtocolSupportLevel.FuturePhase, "USB detection active; Firehose deferred to Phase 3+."),
            new(ServicingProtocol.MediaTekPreloader, "MediaTek Preloader/BROM", ProtocolSupportLevel.FuturePhase, "USB detection active; protocol deferred to Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Xiaomi"),
            ReadAdbPropertiesCapability(),
            ReadFastbootVarsCapability(),
            FutureFirmwareFlashCapability("Fastboot/EDL firmware package flashing for Xiaomi/Redmi/POCO.")
        ],
        vendorIds: ["2717"],
        keywords: ["Xiaomi", "Redmi", "POCO"])
    { }
}

public sealed class SamsungManufacturerModule : ManufacturerModuleBase
{
    public SamsungManufacturerModule() : base(
        brandId: "samsung",
        displayName: "Samsung",
        supportedDeviceFamilies: ["Samsung Galaxy (One UI / Android)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time Samsung USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.SamsungDownloadMode, "Samsung Download Mode", ProtocolSupportLevel.FuturePhase, "USB detection active; Odin protocol deferred to Phase 3+."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.Unsupported, "Consumer Samsung Galaxy devices use Download Mode, not Fastboot.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Samsung"),
            ReadAdbPropertiesCapability(),
            new("unsupported.fastboot", "Standard Fastboot", "Not supported on consumer Samsung Galaxy hardware.",
                ProtocolSupportLevel.Unsupported, ServicingProtocol.Fastboot, IsReadOnly: true,
                UnavailableReason: "Samsung Galaxy devices use Download Mode instead of Fastboot."),
            new("future.download_mode", "Download Mode Diagnostics & Flash", "Authorized TAR/MD5 firmware flashing.",
                ProtocolSupportLevel.FuturePhase, ServicingProtocol.SamsungDownloadMode, IsReadOnly: false,
                UnavailableReason: "Samsung Download Mode protocol is planned for Phase 3+.")
        ],
        vendorIds: ["04E8"],
        keywords: ["Samsung", "Galaxy"])
    { }
}

public sealed class HuaweiManufacturerModule : ManufacturerModuleBase
{
    public HuaweiManufacturerModule() : base(
        brandId: "huawei",
        displayName: "Huawei",
        supportedDeviceFamilies: ["Huawei / Honor (Android / HarmonyOS)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.FuturePhase, "OEM-restricted bootloader workflows planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Huawei"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized Huawei firmware update package workflows.")
        ],
        vendorIds: ["12D1"],
        keywords: ["Huawei", "Honor"])
    { }
}

public sealed class OppoManufacturerModule : ManufacturerModuleBase
{
    public OppoManufacturerModule() : base(
        brandId: "oppo",
        displayName: "OPPO",
        supportedDeviceFamilies: ["OPPO / Realme (ColorOS / Android)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.QualcommEdl, "Qualcomm EDL", ProtocolSupportLevel.FuturePhase, "Planned for Phase 3+."),
            new(ServicingProtocol.MediaTekPreloader, "MediaTek BROM", ProtocolSupportLevel.FuturePhase, "Planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("OPPO"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized OPPO OFP/OZIP package servicing.")
        ],
        vendorIds: ["22D9"],
        keywords: ["OPPO", "Realme"])
    { }
}

public sealed class VivoManufacturerModule : ManufacturerModuleBase
{
    public VivoManufacturerModule() : base(
        brandId: "vivo",
        displayName: "Vivo",
        supportedDeviceFamilies: ["Vivo / iQOO (FuntouchOS / OriginOS)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Read-only device properties via ADB."),
            new(ServicingProtocol.QualcommEdl, "Qualcomm EDL", ProtocolSupportLevel.FuturePhase, "Planned for Phase 3+."),
            new(ServicingProtocol.MediaTekPreloader, "MediaTek BROM", ProtocolSupportLevel.FuturePhase, "Planned for Phase 3+.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Vivo"),
            ReadAdbPropertiesCapability(),
            FutureFirmwareFlashCapability("Authorized Vivo firmware servicing.")
        ],
        vendorIds: ["2D95"],
        keywords: ["Vivo", "iQOO"])
    { }
}
