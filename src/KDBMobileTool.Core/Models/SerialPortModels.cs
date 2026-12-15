namespace KDBMobileTool.Core.Models;

/// <summary>
/// Categorizes a Windows COM/serial port by verified mobile servicing hardware identifiers.
/// </summary>
public enum SerialPortCategory
{
    Unknown = 0,
    QualcommEdl,
    MediaTekPreloader,
    SamsungModem,
    OtherMobile
}

/// <summary>
/// Read-only representation of a Windows COM/serial port enumerated from PnP/WMI.
/// </summary>
public sealed record SerialPortInfo
{
    public required string PortName { get; init; }
    public string Description { get; init; } = "Unknown";
    public string PnpDeviceId { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = "Unknown";
    public string? VendorId { get; init; }
    public string? ProductId { get; init; }
    public SerialPortCategory Category { get; init; } = SerialPortCategory.Unknown;
    public bool IsMobileRelevant => Category != SerialPortCategory.Unknown;
}
