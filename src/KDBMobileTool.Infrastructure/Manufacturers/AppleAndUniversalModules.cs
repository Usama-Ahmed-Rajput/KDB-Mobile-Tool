using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Manufacturers;

/// <summary>
/// Apple iOS / iPadOS module — strictly separated from Android ADB/Fastboot protocols.
/// </summary>
public sealed class AppleManufacturerModule : ManufacturerModuleBase
{
    public AppleManufacturerModule() : base(
        brandId: "apple",
        displayName: "Apple",
        supportedDeviceFamilies: ["iPhone / iPad (iOS / iPadOS)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time Apple USB arrival/removal detection."),
            new(ServicingProtocol.AppleMobileDevice, "Apple Mobile Device USB", ProtocolSupportLevel.ReadOnly, "Apple Mobile Device driver & Recovery/DFU USB inspection."),
            new(ServicingProtocol.Adb, "ADB (Android)", ProtocolSupportLevel.Unsupported, "Not applicable — Apple iOS devices do not use ADB."),
            new(ServicingProtocol.Fastboot, "Fastboot (Android)", ProtocolSupportLevel.Unsupported, "Not applicable — Apple iOS devices do not use Fastboot.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Apple"),
            new("unsupported.adb", "Android ADB", "Not supported on iOS/iPadOS devices.",
                ProtocolSupportLevel.Unsupported, ServicingProtocol.Adb, IsReadOnly: true,
                UnavailableReason: "Apple devices use Apple Mobile Device USB, not Android ADB."),
            new("unsupported.fastboot", "Android Fastboot", "Not supported on iOS/iPadOS devices.",
                ProtocolSupportLevel.Unsupported, ServicingProtocol.Fastboot, IsReadOnly: true,
                UnavailableReason: "Apple devices use Recovery/DFU mode, not Android Fastboot."),
            new("future.ios_restore", "Official IPSW Restore / Diagnostics", "Authorized Apple device diagnostics & restore.",
                ProtocolSupportLevel.FuturePhase, ServicingProtocol.AppleMobileDevice, IsReadOnly: false,
                UnavailableReason: "Planned for a future phase using official Apple Mobile Device interfaces.")
        ],
        vendorIds: ["05AC"],
        keywords: ["Apple", "iPhone", "iPad"])
    { }
}

/// <summary>
/// Universal Android module providing verified ADB and Fastboot read-only diagnostics.
/// </summary>
public sealed class UniversalManufacturerModule : ManufacturerModuleBase
{
    public UniversalManufacturerModule() : base(
        brandId: "universal",
        displayName: "Universal",
        supportedDeviceFamilies: ["Universal Android (Google Pixel, OnePlus, Sony, Generic AOSP)"],
        supportedProtocols:
        [
            new(ServicingProtocol.UsbPnp, "Windows USB PnP", ProtocolSupportLevel.Supported, "Real-time USB & driver detection."),
            new(ServicingProtocol.MtpPtp, "MTP / PTP", ProtocolSupportLevel.ReadOnly, "USB endpoint classification."),
            new(ServicingProtocol.Adb, "ADB", ProtocolSupportLevel.ReadOnly, "Verified read-only ADB device properties."),
            new(ServicingProtocol.Fastboot, "Fastboot", ProtocolSupportLevel.ReadOnly, "Verified read-only Fastboot bootloader variables.")
        ],
        capabilities:
        [
            ReadUsbAndDriverCapability("Universal Android"),
            ReadAdbPropertiesCapability(),
            ReadFastbootVarsCapability(),
            FutureFirmwareFlashCapability("Authorized generic Fastboot image flashing.")
        ],
        vendorIds: ["18D1", "2A70", "0FCE", "0BB4", "19D2", "2A45", "2B0E"],
        keywords: ["Android", "Google", "Pixel", "OnePlus"])
    { }

    public override bool MatchesDevice(UnifiedDeviceInfo? device)
    {
        if (device is null)
        {
            return false;
        }

        // Never match Apple devices as Universal Android.
        if (device.UsbInfo?.VendorId?.Equals("05AC", StringComparison.OrdinalIgnoreCase) == true ||
            device.Manufacturer.Contains("Apple", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return base.MatchesDevice(device) ||
               device.AdbInfo is not null ||
               device.FastbootInfo is not null ||
               device.UsbInfo?.IsMobileServicingDevice == true;
    }
}
