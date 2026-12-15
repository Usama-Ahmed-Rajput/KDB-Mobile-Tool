namespace KDBMobileTool.Core.Models;

/// <summary>
/// Indicates the level of support a manufacturer module provides for a protocol or capability.
/// </summary>
public enum ProtocolSupportLevel
{
    Supported,
    ReadOnly,
    FuturePhase,
    Unsupported
}

/// <summary>
/// Device communication protocols modeled in KDB MOBILE TOOL.
/// </summary>
public enum ServicingProtocol
{
    UsbPnp,
    MtpPtp,
    Adb,
    Fastboot,
    SamsungDownloadMode,
    QualcommEdl,
    MediaTekPreloader,
    AppleMobileDevice
}

/// <summary>
/// Describes a protocol compatibility entry for a manufacturer module.
/// </summary>
public sealed record ManufacturerProtocolSupport(
    ServicingProtocol Protocol,
    string ProtocolName,
    ProtocolSupportLevel SupportLevel,
    string Notes)
{
    public string SupportBadge => SupportLevel switch
    {
        ProtocolSupportLevel.Supported => "Supported",
        ProtocolSupportLevel.ReadOnly => "Read-Only",
        ProtocolSupportLevel.FuturePhase => "Future Phase",
        _ => "Unsupported"
    };
}

/// <summary>
/// Describes a single capability (read-only diagnostic or future/unsupported feature) exposed by a manufacturer module.
/// </summary>
public sealed record ManufacturerCapability(
    string Id,
    string Name,
    string Description,
    ProtocolSupportLevel SupportLevel,
    ServicingProtocol RequiredProtocol,
    UnifiedConnectionMode? RequiredConnectionMode = null,
    bool IsReadOnly = true,
    string? UnavailableReason = null)
{
    public bool IsActionAvailable => SupportLevel is ProtocolSupportLevel.Supported or ProtocolSupportLevel.ReadOnly;

    public string SupportBadge => SupportLevel switch
    {
        ProtocolSupportLevel.Supported => "Supported",
        ProtocolSupportLevel.ReadOnly => "Read-Only",
        ProtocolSupportLevel.FuturePhase => "Future Phase",
        _ => "Unsupported"
    };
}
