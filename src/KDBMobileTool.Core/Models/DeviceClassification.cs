namespace KDBMobileTool.Core.Models;

/// <summary>
/// Mobile servicing interface classification derived from verified Windows PnP attributes.
/// </summary>
public enum MobileDeviceCategory
{
    None = 0,
    AndroidMtpPtp,
    AndroidComposite,
    AdbInterface,
    FastbootInterface,
    SamsungMobile,
    XiaomiMobile,
    QualcommEdl,
    MediaTekPreloader,
    AppleMobile,
    VerifiedMobileOther
}

/// <summary>
/// Result of classifying a Windows USB PnP device.
/// </summary>
public sealed record DeviceClassificationResult(
    MobileDeviceCategory Category,
    string InterfaceLabel,
    string MatchReason)
{
    public bool IsMobileServicingDevice => Category != MobileDeviceCategory.None;

    public static DeviceClassificationResult NonMobile(string reason) =>
        new(MobileDeviceCategory.None, "General USB", reason);
}
