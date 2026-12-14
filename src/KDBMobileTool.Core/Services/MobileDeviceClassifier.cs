using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Modular Windows PnP classifier that separates verified mobile servicing interfaces
/// from general laptop hardware, HID peripherals, cameras, Bluetooth, GNSS sensors, and hubs.
/// </summary>
public sealed class MobileDeviceClassifier : IMobileDeviceClassifier
{
    private static readonly HashSet<string> ExcludedHubServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "usbhub", "usbhub3", "usbxhci", "usbehci", "usbuhci", "usbohci"
    };

    private static readonly HashSet<string> ExcludedPnpClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "HIDClass",
        "Mouse",
        "Keyboard",
        "Camera",
        "Image",
        "Bluetooth",
        "Sensor",
        "Sensors",
        "MEDIA",
        "AudioEndpoint",
        "Printer",
        "Net",
        "Biometric",
        "SmartCardReader",
        "DiskDrive",
        "CDROM",
        "USBSTOR"
    };

    private static readonly HashSet<string> ExcludedServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "mouhid", "kbdhid", "hidusb", "hidbth",
        "usbvideo",
        "BTHUSB", "ibtusb", "RtkBtFilter", "QCA_BT", "BthLEEnum",
        "usbaudio", "usbaudio2", "USBSTOR"
    };

    private static readonly HashSet<string> KnownAndroidOemVids = new(StringComparer.OrdinalIgnoreCase)
    {
        "18D1", // Google
        "04E8", // Samsung
        "2717", // Xiaomi
        "2A70", // OnePlus
        "22D9", // OPPO / Realme
        "2D95", // vivo
        "22B8", // Motorola
        "0FCE", // Sony Mobile
        "0BB4", // HTC
        "12D1", // Huawei
        "19D2", // ZTE
        "2A45", // Meizu
        "2B0E"  // Nothing / OEM
    };

    private static readonly HashSet<string> AppleMobilePids = new(StringComparer.OrdinalIgnoreCase)
    {
        "12A8", "12AB", "1227", "1281", "12A0", "129F", "129C", "129A", "1297", "1294", "1292", "1290"
    };

    private static readonly HashSet<string> QualcommEdlPids = new(StringComparer.OrdinalIgnoreCase)
    {
        "9008", "900E", "9091", "901D", "9025"
    };

    private static readonly HashSet<string> MediaTekPreloaderPids = new(StringComparer.OrdinalIgnoreCase)
    {
        "2000", "0003", "2001", "20FF"
    };

    public DeviceClassificationResult Classify(UsbDeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        // 1. Strict Exclusions: Never classify hubs, HID peripherals, cameras, BT, or GNSS as phones.
        if (IsExcludedHardware(device, out var exclusionReason))
        {
            return DeviceClassificationResult.NonMobile(exclusionReason);
        }

        var combinedText = $"{device.Name} {device.Description} {device.Manufacturer}".Trim();

        // 2. Qualcomm EDL / HS-USB QDLoader
        if (IsQualcommEdl(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.QualcommEdl,
                "Qualcomm EDL / HS-USB",
                "Matched verified Qualcomm HS-USB QDLoader identifier.");
        }

        // 3. MediaTek Preloader / BROM
        if (IsMediaTekPreloader(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.MediaTekPreloader,
                "MediaTek Preloader / BROM",
                "Matched verified MediaTek Preloader/BROM identifier.");
        }

        // 4. Apple Mobile Device USB (iPhone / iPad / Recovery / DFU)
        if (IsAppleMobileDevice(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.AppleMobile,
                "Apple Mobile Device USB",
                "Matched verified Apple Mobile Device USB identifier.");
        }

        // 5. Fastboot / Bootloader Interface
        if (IsFastbootInterface(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.FastbootInterface,
                "Fastboot Interface",
                "Matched verified Fastboot / Bootloader interface.");
        }

        // 6. ADB Interface
        if (IsAdbInterface(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.AdbInterface,
                "ADB Interface",
                "Matched verified Android Debug Bridge (ADB) interface.");
        }

        // 7. Samsung Mobile USB
        if (IsSamsungMobile(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.SamsungMobile,
                "Samsung Mobile USB",
                "Matched verified Samsung Mobile USB profile.");
        }

        // 8. Xiaomi Mobile USB
        if (IsXiaomiMobile(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.XiaomiMobile,
                "Xiaomi Mobile USB",
                "Matched verified Xiaomi Mobile USB profile.");
        }

        // 9. Android MTP / PTP Interface
        if (IsAndroidMtpOrPtp(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.AndroidMtpPtp,
                "Android MTP / PTP",
                "Matched Windows Portable Device (MTP/PTP) mobile profile.");
        }

        // 10. Android Composite USB
        if (IsAndroidComposite(device, combinedText))
        {
            return new DeviceClassificationResult(
                MobileDeviceCategory.AndroidComposite,
                "Android Composite USB",
                "Matched verified Android OEM composite USB profile.");
        }

        return DeviceClassificationResult.NonMobile("Unrecognized or general USB hardware.");
    }

    private static bool IsExcludedHardware(UsbDeviceInfo device, out string reason)
    {
        if (device.DeviceId.StartsWith("USB\\ROOT_HUB", StringComparison.OrdinalIgnoreCase) ||
            ExcludedHubServices.Contains(device.Service))
        {
            reason = "Excluded USB root hub or host controller.";
            return true;
        }

        if (ExcludedPnpClasses.Contains(device.PnpClass))
        {
            reason = $"Excluded PnP class '{device.PnpClass}'.";
            return true;
        }

        if (ExcludedServices.Contains(device.Service))
        {
            reason = $"Excluded driver service '{device.Service}'.";
            return true;
        }

        if (device.CompatibleIds.Any(id =>
                id.Contains("USB\\Class_03", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("USB\\Class_0E", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("USB\\Class_E0", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("USB\\Class_01", StringComparison.OrdinalIgnoreCase)))
        {
            reason = "Excluded standard USB HID/Video/Bluetooth/Audio class.";
            return true;
        }

        var text = $"{device.Name} {device.Description}";
        if (ContainsAny(text, "Integrated Camera", "Webcam", "Bluetooth", "GNSS", "GPS Sensor", "Geolocation", "Touchpad", "Optical Mouse", "USB Keyboard"))
        {
            reason = "Excluded internal laptop hardware or generic peripheral.";
            return true;
        }

        reason = string.Empty;
        return false;
    }

    private static bool IsQualcommEdl(UsbDeviceInfo device, string text)
    {
        if (string.Equals(device.VendorId, "05C6", StringComparison.OrdinalIgnoreCase) &&
            device.ProductId is not null &&
            QualcommEdlPids.Contains(device.ProductId))
        {
            return true;
        }

        return ContainsAny(text, "QDLoader 9008", "Qualcomm HS-USB");
    }

    private static bool IsMediaTekPreloader(UsbDeviceInfo device, string text)
    {
        if (string.Equals(device.VendorId, "0E8D", StringComparison.OrdinalIgnoreCase) &&
            device.ProductId is not null &&
            MediaTekPreloaderPids.Contains(device.ProductId))
        {
            return true;
        }

        return ContainsAny(text, "MediaTek Preloader", "MTK USB Port", "MediaTek DA USB");
    }

    private static bool IsAppleMobileDevice(UsbDeviceInfo device, string text)
    {
        if (!string.Equals(device.VendorId, "05AC", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (device.ProductId is not null && AppleMobilePids.Contains(device.ProductId))
        {
            return true;
        }

        if (device.Service.Contains("USBAAPL", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return ContainsAny(text, "Apple Mobile Device", "iPhone", "iPad", "Apple Recovery", "Apple DFU");
    }

    private static bool IsFastbootInterface(UsbDeviceInfo device, string text)
    {
        if (string.Equals(device.VendorId, "18D1", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(device.ProductId, "D00D", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(device.ProductId, "4EE0", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return ContainsAny(text, "Fastboot", "Android Bootloader Interface");
    }

    private static bool IsAdbInterface(UsbDeviceInfo device, string text)
    {
        if (device.PnpClass.Equals("AndroidUsbDeviceClass", StringComparison.OrdinalIgnoreCase) ||
            device.Service.Equals("android_winusb", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(device.VendorId, "18D1", StringComparison.OrdinalIgnoreCase) &&
            (string.Equals(device.ProductId, "4EE7", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(device.ProductId, "D002", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(device.ProductId, "4EE2", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return ContainsAny(text, "ADB Interface", "Android ADB", "Composite ADB");
    }

    private static bool IsSamsungMobile(UsbDeviceInfo device, string text)
    {
        if (!string.Equals(device.VendorId, "04E8", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (device.Service.StartsWith("ssud", StringComparison.OrdinalIgnoreCase) ||
            device.Service.StartsWith("dg_ssud", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return ContainsAny(text, "SAMSUNG Mobile", "SAMSUNG Android", "Galaxy", "Download Mode", "MTP");
    }

    private static bool IsXiaomiMobile(UsbDeviceInfo device, string text)
    {
        if (!string.Equals(device.VendorId, "2717", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return device.PnpClass.Equals("WPD", StringComparison.OrdinalIgnoreCase) ||
               device.Service.Equals("usbccgp", StringComparison.OrdinalIgnoreCase) ||
               ContainsAny(text, "Xiaomi", "Redmi", "POCO", "MTP", "ADB", "Fastboot");
    }

    private static bool IsAndroidMtpOrPtp(UsbDeviceInfo device, string text)
    {
        var isMtpPtp = device.PnpClass.Equals("WPD", StringComparison.OrdinalIgnoreCase) ||
                       device.CompatibleIds.Any(id =>
                           id.Contains("USB\\MS_COMP_MTP", StringComparison.OrdinalIgnoreCase) ||
                           id.Contains("USB\\Class_06&SubClass_01", StringComparison.OrdinalIgnoreCase));

        if (!isMtpPtp)
        {
            return false;
        }

        if (device.VendorId is not null && KnownAndroidOemVids.Contains(device.VendorId))
        {
            return true;
        }

        return ContainsAny(text, "Android", "MTP", "Galaxy", "Pixel", "Xiaomi", "Redmi", "POCO", "OnePlus", "OPPO", "vivo", "Realme", "Huawei", "Motorola", "Nothing");
    }

    private static bool IsAndroidComposite(UsbDeviceInfo device, string text)
    {
        if (device.VendorId is null || !KnownAndroidOemVids.Contains(device.VendorId))
        {
            return false;
        }

        return device.Service.Equals("usbccgp", StringComparison.OrdinalIgnoreCase) ||
               ContainsAny(text, "Android", "Mobile");
    }

    private static bool ContainsAny(string source, params string[] terms)
    {
        foreach (var term in terms)
        {
            if (source.Contains(term, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
