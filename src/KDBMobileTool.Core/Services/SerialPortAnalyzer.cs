using System.Text.RegularExpressions;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Pure read-only analyzer for Windows COM port categorization, USB correlation, and chipset synthesis.
/// </summary>
public static partial class SerialPortAnalyzer
{
    private static readonly HashSet<string> QualcommEdlPids = new(StringComparer.OrdinalIgnoreCase)
    {
        "9008", "900E", "9091", "901D", "9025"
    };

    private static readonly HashSet<string> MediaTekPids = new(StringComparer.OrdinalIgnoreCase)
    {
        "2000", "0003", "2001", "20FF"
    };

    [GeneratedRegex(@"\((COM\d+)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComPortRegex();

    public static string? ExtractPortName(string? nameOrCaption)
    {
        if (string.IsNullOrWhiteSpace(nameOrCaption))
        {
            return null;
        }

        var match = ComPortRegex().Match(nameOrCaption);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    public static SerialPortCategory CategorizePort(
        string? description,
        string? manufacturer,
        string? vendorId,
        string? productId)
    {
        var text = $"{description} {manufacturer}".Trim();

        // Qualcomm HS-USB QDLoader / Diagnostics
        if ((string.Equals(vendorId, "05C6", StringComparison.OrdinalIgnoreCase) &&
             productId is not null && QualcommEdlPids.Contains(productId)) ||
            text.Contains("QDLoader", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("9008", StringComparison.OrdinalIgnoreCase))
        {
            return SerialPortCategory.QualcommEdl;
        }

        // MediaTek Preloader / BROM / VCOM
        if ((string.Equals(vendorId, "0E8D", StringComparison.OrdinalIgnoreCase) &&
             productId is not null && MediaTekPids.Contains(productId)) ||
            text.Contains("MediaTek PreLoader", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("MTK USB Port", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("MediaTek USB Port", StringComparison.OrdinalIgnoreCase))
        {
            return SerialPortCategory.MediaTekPreloader;
        }

        // Samsung Mobile USB Modem / Download Mode
        if (string.Equals(vendorId, "04E8", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("SAMSUNG Mobile USB Modem", StringComparison.OrdinalIgnoreCase))
        {
            return SerialPortCategory.SamsungModem;
        }

        // Other known mobile OEM serial/diag interfaces
        if (text.Contains("Spreadtrum", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("Unisoc", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("HUAWEI Mobile Connect", StringComparison.OrdinalIgnoreCase))
        {
            return SerialPortCategory.OtherMobile;
        }

        return SerialPortCategory.Unknown;
    }

    public static SerialPortInfo? CorrelatePort(
        UsbDeviceInfo? usb,
        IReadOnlyList<SerialPortInfo> ports)
    {
        if (usb is null || ports.Count == 0)
        {
            return null;
        }

        // 1. Exact PnPDeviceID match
        var exact = ports.FirstOrDefault(p =>
            !string.IsNullOrWhiteSpace(p.PnpDeviceId) &&
            p.PnpDeviceId.Equals(usb.DeviceId, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact;
        }

        // 2. Match by VID+PID when only one mobile-relevant port shares that VID+PID
        if (!string.IsNullOrWhiteSpace(usb.VendorId) && !string.IsNullOrWhiteSpace(usb.ProductId))
        {
            var vidPidMatches = ports
                .Where(p =>
                    p.IsMobileRelevant &&
                    string.Equals(p.VendorId, usb.VendorId, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(p.ProductId, usb.ProductId, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (vidPidMatches.Count == 1)
            {
                return vidPidMatches[0];
            }
        }

        // 3. Match by Qualcomm/MediaTek/Samsung category when unambiguous
        if (usb.MobileCategory == MobileDeviceCategory.QualcommEdl)
        {
            var qcom = ports.Where(p => p.Category == SerialPortCategory.QualcommEdl).ToList();
            if (qcom.Count == 1)
            {
                return qcom[0];
            }
        }

        if (usb.MobileCategory == MobileDeviceCategory.MediaTekPreloader)
        {
            var mtk = ports.Where(p => p.Category == SerialPortCategory.MediaTekPreloader).ToList();
            if (mtk.Count == 1)
            {
                return mtk[0];
            }
        }

        if (usb.MobileCategory == MobileDeviceCategory.SamsungMobile)
        {
            var sam = ports.Where(p => p.Category == SerialPortCategory.SamsungModem).ToList();
            if (sam.Count == 1)
            {
                return sam[0];
            }
        }

        return null;
    }

    public static DeviceChipsetInfo BuildChipsetInfo(
        UsbDeviceInfo? usb,
        AdbDeviceInfo? adb,
        FastbootDeviceInfo? fb,
        SerialPortInfo? port,
        UnifiedConnectionMode mode)
    {
        var platform = FirstKnown(adb?.BoardPlatform);
        var board = FirstKnown(adb?.Hardware, adb?.BootHardware, fb?.Product);
        var bootloaderState = fb is not null && fb.UnlockedState != "Unknown"
            ? fb.UnlockedState
            : "Unknown";
        var serialPort = port?.PortName ?? "None";

        var vendor = InferChipsetVendor(platform, board, usb, port, mode);

        var sources = new List<string>();
        if (adb is not null && (platform != "Unknown" || board != "Unknown"))
        {
            sources.Add("ADB");
        }
        if (fb is not null && (board != "Unknown" || bootloaderState != "Unknown"))
        {
            sources.Add("Fastboot");
        }
        if (port is not null || mode is UnifiedConnectionMode.QualcommEdl or UnifiedConnectionMode.MediaTekBrom or UnifiedConnectionMode.SamsungDownloadMode)
        {
            sources.Add("Windows PnP");
        }

        return new DeviceChipsetInfo
        {
            Vendor = vendor,
            Platform = platform,
            Board = board,
            BootloaderState = bootloaderState,
            SerialPortName = serialPort,
            Source = sources.Count > 0 ? string.Join(" + ", sources) : "Unavailable"
        };
    }

    private static string InferChipsetVendor(
        string platform,
        string board,
        UsbDeviceInfo? usb,
        SerialPortInfo? port,
        UnifiedConnectionMode mode)
    {
        if (mode == UnifiedConnectionMode.QualcommEdl ||
            port?.Category == SerialPortCategory.QualcommEdl ||
            usb?.MobileCategory == MobileDeviceCategory.QualcommEdl)
        {
            return "Qualcomm";
        }

        if (mode == UnifiedConnectionMode.MediaTekBrom ||
            port?.Category == SerialPortCategory.MediaTekPreloader ||
            usb?.MobileCategory == MobileDeviceCategory.MediaTekPreloader)
        {
            return "MediaTek";
        }

        var combined = $"{platform} {board}".Trim();
        if (combined.Contains("qcom", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("msm", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("sdm", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("sm", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("lahaina", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("taro", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("kalama", StringComparison.OrdinalIgnoreCase))
        {
            return "Qualcomm";
        }

        if (combined.Contains("mt", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("mediatek", StringComparison.OrdinalIgnoreCase))
        {
            return "MediaTek";
        }

        if (combined.Contains("exynos", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("s5e", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("universal", StringComparison.OrdinalIgnoreCase))
        {
            return "Samsung Exynos";
        }

        if (combined.Contains("kirin", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("hi", StringComparison.OrdinalIgnoreCase))
        {
            return "HiSilicon";
        }

        if (combined.Contains("gs", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("tensor", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("zuma", StringComparison.OrdinalIgnoreCase))
        {
            return "Google Tensor";
        }

        if (combined.Contains("ums", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("sc", StringComparison.OrdinalIgnoreCase) ||
            combined.Contains("unisoc", StringComparison.OrdinalIgnoreCase))
        {
            return "Unisoc";
        }

        if (usb?.MobileCategory == MobileDeviceCategory.AppleMobile)
        {
            return "Apple Silicon";
        }

        return "Unknown";
    }

    private static string FirstKnown(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate) &&
                !candidate.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
            {
                return candidate.Trim();
            }
        }

        return "Unknown";
    }
}
