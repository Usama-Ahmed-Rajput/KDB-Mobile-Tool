namespace KDBMobileTool.Core.Models;

/// <summary>
/// Structured read-only technician diagnostic report for a connected device or workstation state.
/// </summary>
public sealed record DiagnosticReport
{
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public string ApplicationVersion { get; init; } = "1.0.2";
    public string DeviceIdentity { get; init; } = "No Device Selected";
    public string Manufacturer { get; init; } = "Unknown";
    public string Model { get; init; } = "Unknown";
    public string SerialNumber { get; init; } = "Unknown";
    public string ConnectionMode { get; init; } = "Unknown";
    public DeviceChipsetInfo Chipset { get; init; } = new();
    public string UsbStatus { get; init; } = "Not Detected";
    public string AdbStatus { get; init; } = "Not Active";
    public string FastbootStatus { get; init; } = "Not Active";
    public string DriverHealth { get; init; } = "Not Scanned";
    public IReadOnlyList<SerialPortInfo> CorrelatedPorts { get; init; } = Array.Empty<SerialPortInfo>();
    public DateTimeOffset? FirstDetectedAt { get; init; }
    public DateTimeOffset? LastUpdatedAt { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> UnavailableFields { get; init; } = Array.Empty<string>();
    public string OverallHealth { get; init; } = "Unknown";
    public IReadOnlyList<DiagnosticRuleResult> DetailedFindings { get; init; } = Array.Empty<DiagnosticRuleResult>();
    public FirmwarePackageMetadata? InspectedFirmware { get; init; }
    public CompatibilityCheckResult? FirmwareCompatibility { get; init; }
}
