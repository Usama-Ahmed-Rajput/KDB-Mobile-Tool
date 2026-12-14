using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Tests;

public sealed class MobileDeviceClassifierTests
{
    private readonly MobileDeviceClassifier _classifier = new();

    [Fact]
    public void Mouse_IsNotClassifiedAsMobileDevice()
    {
        var mouse = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_046D&PID_C077\6&1234&0&1",
            Name = "HID-compliant mouse",
            Manufacturer = "Logitech",
            PnpClass = "Mouse",
            Service = "mouhid",
            VendorId = "046D",
            ProductId = "C077"
        };

        var result = _classifier.Classify(mouse);
        Assert.False(result.IsMobileServicingDevice);
        Assert.Equal(MobileDeviceCategory.None, result.Category);
    }

    [Fact]
    public void IntegratedCamera_IsExcluded()
    {
        var camera = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_04F2&PID_B6D9&MI_00\7&2345&0&0000",
            Name = "Integrated Camera",
            PnpClass = "Camera",
            Service = "usbvideo",
            VendorId = "04F2",
            ProductId = "B6D9"
        };

        var result = _classifier.Classify(camera);
        Assert.False(result.IsMobileServicingDevice);
    }

    [Fact]
    public void BluetoothHardware_IsExcluded()
    {
        var bt = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_8087&PID_0029\5&1234&0&14",
            Name = "Intel(R) Wireless Bluetooth(R)",
            Manufacturer = "Intel Corporation",
            PnpClass = "Bluetooth",
            Service = "BTHUSB",
            VendorId = "8087",
            ProductId = "0029"
        };

        var result = _classifier.Classify(bt);
        Assert.False(result.IsMobileServicingDevice);
    }

    [Fact]
    public void UsbRootHub_IsExcluded()
    {
        var hub = new UsbDeviceInfo
        {
            DeviceId = @"USB\ROOT_HUB30\4&223344&0&0",
            Name = "USB Root Hub (USB 3.0)",
            PnpClass = "USB",
            Service = "usbhub3"
        };

        var result = _classifier.Classify(hub);
        Assert.False(result.IsMobileServicingDevice);
    }

    [Fact]
    public void UnknownUsbHardware_IsNotFalselyIdentifiedAsPhone()
    {
        var unknown = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_ABCD&PID_1234\0001",
            Name = "USB Composite Device",
            Manufacturer = "Unknown",
            PnpClass = "USB",
            Service = "usbccgp",
            VendorId = "ABCD",
            ProductId = "1234"
        };

        var result = _classifier.Classify(unknown);
        Assert.False(result.IsMobileServicingDevice);
    }

    [Fact]
    public void VerifiedAndroidInterfaces_AreClassifiedCorrectly()
    {
        var adb = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_4EE7\FA69",
            Name = "Android Composite ADB Interface",
            Manufacturer = "Google Inc.",
            PnpClass = "AndroidUsbDeviceClass",
            VendorId = "18D1",
            ProductId = "4EE7"
        };
        Assert.Equal(MobileDeviceCategory.AdbInterface, _classifier.Classify(adb).Category);

        var fastboot = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_18D1&PID_D00D\FA69",
            Name = "Android Bootloader Interface",
            VendorId = "18D1",
            ProductId = "D00D"
        };
        Assert.Equal(MobileDeviceCategory.FastbootInterface, _classifier.Classify(fastboot).Category);

        var samsung = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_04E8&PID_6860\R58N123",
            Name = "SAMSUNG Mobile USB Composite Device",
            Service = "dg_ssudbus",
            VendorId = "04E8",
            ProductId = "6860"
        };
        Assert.Equal(MobileDeviceCategory.SamsungMobile, _classifier.Classify(samsung).Category);

        var xiaomi = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_2717&PID_FF40\XIAOMI1",
            Name = "Xiaomi Redmi MTP Device",
            PnpClass = "WPD",
            VendorId = "2717",
            ProductId = "FF40"
        };
        Assert.Equal(MobileDeviceCategory.XiaomiMobile, _classifier.Classify(xiaomi).Category);

        var edl = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05C6&PID_9008\6&112233",
            Name = "Qualcomm HS-USB QDLoader 9008",
            PnpClass = "Ports",
            VendorId = "05C6",
            ProductId = "9008"
        };
        Assert.Equal(MobileDeviceCategory.QualcommEdl, _classifier.Classify(edl).Category);

        var mtk = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_0E8D&PID_2000\5&112233",
            Name = "MediaTek Preloader USB VCOM Port",
            PnpClass = "Ports",
            VendorId = "0E8D",
            ProductId = "2000"
        };
        Assert.Equal(MobileDeviceCategory.MediaTekPreloader, _classifier.Classify(mtk).Category);
    }

    [Fact]
    public void VerifiedAppleInterface_IsClassifiedCorrectly()
    {
        var iphone = new UsbDeviceInfo
        {
            DeviceId = @"USB\VID_05AC&PID_12A8\00008110",
            Name = "Apple Mobile Device USB Driver",
            Manufacturer = "Apple Inc.",
            Service = "USBAAPL64",
            VendorId = "05AC",
            ProductId = "12A8"
        };

        var result = _classifier.Classify(iphone);
        Assert.True(result.IsMobileServicingDevice);
        Assert.Equal(MobileDeviceCategory.AppleMobile, result.Category);
    }
}
