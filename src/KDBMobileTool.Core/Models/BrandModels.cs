namespace KDBMobileTool.Core.Models;

/// <summary>
/// Represents a manufacturer workspace entry in the top brand toolbar.
/// </summary>
public sealed record BrandProfile(
    string Id,
    string ShortCode,
    string DisplayName,
    string TargetPlatform,
    string ModuleStatus,
    string Description,
    IReadOnlyList<string> PlannedCapabilities,
    bool SupportsFirmwareSelection);

/// <summary>
/// Provides the 13 supported manufacturer brand profiles for Phase 1.3 UI navigation.
/// All servicing operations remain marked as future-phase.
/// </summary>
public static class BrandCatalog
{
    public static IReadOnlyList<BrandProfile> All { get; } =
    [
        Create("xiaomi", "MI", "Xiaomi", "Android / HyperOS / MIUI", "Qualcomm EDL, MediaTek BROM, Fastboot & ADB preparation."),
        Create("samsung", "SM", "Samsung", "Android / One UI", "Samsung Mobile USB, Download Mode & ADB preparation."),
        Create("huawei", "HW", "Huawei", "Android / HarmonyOS", "Huawei USB COM, Fastboot & HiSuite interface preparation."),
        Create("oppo", "OP", "OPPO", "Android / ColorOS", "OPPO Qualcomm/MediaTek USB & ADB interface preparation."),
        Create("vivo", "VV", "Vivo", "Android / FuntouchOS", "Vivo Qualcomm/MediaTek USB & ADB interface preparation."),
        Create("lg", "LG", "LG", "Android", "LG Mobile USB, Download Mode & ADB interface preparation."),
        Create("nokia", "NK", "Nokia", "Android", "Nokia HMD Fastboot & ADB interface preparation."),
        Create("lenovo", "LN", "Lenovo", "Android / Tablet", "Lenovo Qualcomm/MediaTek USB & ADB interface preparation."),
        Create("tecno", "TC", "Tecno", "Android / HiOS", "Tecno MediaTek Preloader/BROM & ADB interface preparation."),
        Create("infinix", "IX", "Infinix", "Android / XOS", "Infinix MediaTek Preloader/BROM & ADB interface preparation."),
        Create("motorola", "MT", "Motorola", "Android", "Motorola Fastboot & ADB interface preparation."),
        Create("apple", "AP", "Apple", "iOS / iPadOS", "Apple Mobile Device USB, Recovery & DFU detection preparation.", supportsFirmware: false),
        Create("universal", "UN", "Universal", "Multi-Platform USB", "Generic Android MTP/PTP, ADB & Fastboot USB inspection.")
    ];

    private static BrandProfile Create(
        string id,
        string shortCode,
        string name,
        string platform,
        string description,
        bool supportsFirmware = true) =>
        new(
            Id: id,
            ShortCode: shortCode,
            DisplayName: name,
            TargetPlatform: platform,
            ModuleStatus: "Unavailable in Phase 1.3 (Phase 2+)",
            Description: description,
            PlannedCapabilities:
            [
                "Device identification & interface verification (Phase 2+)",
                "Legitimate protocol diagnostics (Phase 2+)",
                "Authorized servicing workflows (Future Phase)"
            ],
            SupportsFirmwareSelection: supportsFirmware);
}
