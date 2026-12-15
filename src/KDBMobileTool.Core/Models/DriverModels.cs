namespace KDBMobileTool.Core.Models;

/// <summary>
/// Health state of a Windows USB device driver derived from PnP error codes and status.
/// </summary>
public enum DriverHealthStatus
{
    Unknown = 0,
    Healthy,
    MissingDriver,
    DriverError,
    Disabled
}

/// <summary>
/// Recognized mobile interface role based on verified PnP attributes and Hardware IDs.
/// </summary>
public enum DriverInterfaceRole
{
    GeneralUsb = 0,
    AdbInterface,
    FastbootInterface,
    MtpInterface,
    OemUsb,
    UnknownMobileUsb
}

/// <summary>
/// Structured PnP error and health status for a device driver.
/// </summary>
public sealed record DriverStatus(
    DriverHealthStatus Health,
    uint? PnpErrorCode,
    string StatusText,
    string? DiagnosticDetail = null);

/// <summary>
/// Non-intrusive technician guidance for resolving missing or broken drivers.
/// </summary>
public sealed record DriverGuidanceInfo(
    string OemName,
    string RecommendedSource,
    string InstallSteps,
    string RescanInstruction);

/// <summary>
/// Complete read-only Windows driver inspection record for a USB device.
/// </summary>
public sealed record DriverInfo
{
    public required string DeviceId { get; init; }
    public string DeviceName { get; init; } = "Unknown";
    public string HardwareId { get; init; } = "Unknown";
    public IReadOnlyList<string> CompatibleIds { get; init; } = Array.Empty<string>();
    public string Manufacturer { get; init; } = "Unknown";
    public string OemCategory { get; init; } = "Unknown";
    public DriverInterfaceRole InterfaceRole { get; init; } = DriverInterfaceRole.GeneralUsb;

    public string DriverProvider { get; init; } = "Unknown";
    public string DriverVersion { get; init; } = "Unknown";
    public string DriverDate { get; init; } = "Unknown";
    public string InfName { get; init; } = "Unknown";
    public string Signer { get; init; } = "Unknown";
    public bool IsSigned { get; init; }

    public required DriverStatus Status { get; init; }
    public DriverGuidanceInfo? Guidance { get; init; }

    public string InterfaceRoleDisplay => InterfaceRole switch
    {
        DriverInterfaceRole.AdbInterface => "ADB Interface",
        DriverInterfaceRole.FastbootInterface => "Fastboot Interface",
        DriverInterfaceRole.MtpInterface => "MTP / PTP Interface",
        DriverInterfaceRole.OemUsb => "OEM Mobile USB",
        DriverInterfaceRole.UnknownMobileUsb => "Unknown Mobile USB",
        _ => "General USB"
    };

    public string ErrorCodeDisplay =>
        Status.PnpErrorCode.HasValue ? $"Code {Status.PnpErrorCode.Value}" : "None";

    public string DigitalSignatureDisplay =>
        IsSigned
            ? (Signer != "Unknown" ? $"Signed ({Signer})" : "Signed")
            : "Unsigned / Unknown";

    public string CompatibleIdsDisplay =>
        CompatibleIds.Count > 0 ? string.Join(", ", CompatibleIds) : "Unknown";
}

/// <summary>
/// Result of a Windows driver inspection scan.
/// </summary>
public sealed record DriverInspectionResult(
    bool Success,
    string Message,
    TimeSpan Duration,
    IReadOnlyList<DriverInfo> Drivers)
{
    public int TotalDevices => Drivers.Count;
    public int HealthyCount => Drivers.Count(d => d.Status.Health == DriverHealthStatus.Healthy);
    public int MissingCount => Drivers.Count(d => d.Status.Health == DriverHealthStatus.MissingDriver);
    public int ProblematicCount => Drivers.Count(d => d.Status.Health is DriverHealthStatus.DriverError or DriverHealthStatus.Disabled);
}

/// <summary>
/// Raw WMI PnP entity snapshot used for testable driver analysis.
/// </summary>
public sealed record RawPnpDeviceRecord(
    string DeviceId,
    string? Name,
    string? Description,
    string? Manufacturer,
    string? HardwareId,
    IReadOnlyList<string> CompatibleIds,
    string? PnpClass,
    string? Service,
    uint? ConfigManagerErrorCode,
    string? Status);

/// <summary>
/// Raw WMI signed driver snapshot used for testable driver analysis.
/// </summary>
public sealed record RawSignedDriverRecord(
    string DeviceId,
    string? DriverProviderName,
    string? DriverVersion,
    string? DriverDate,
    string? InfName,
    bool? IsSigned,
    string? Signer);
