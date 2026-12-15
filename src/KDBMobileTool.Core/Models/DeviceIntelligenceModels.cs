namespace KDBMobileTool.Core.Models;

/// <summary>
/// Confidence level for multi-source read-only device identification.
/// </summary>
public enum IdentificationConfidence
{
    Unknown = 0,
    Partial,
    HighConfidence,
    Confirmed
}

/// <summary>
/// Distinguishes directly observed device properties from inferred or unavailable values.
/// </summary>
public enum PropertyOrigin
{
    Unavailable = 0,
    Detected,
    Inferred
}

/// <summary>
/// Represents a hardware attribute with explicit provenance.
/// </summary>
public sealed record HardwareFieldValue(
    string Value,
    PropertyOrigin Origin,
    string Source)
{
    public string DisplayWithOrigin => Origin switch
    {
        PropertyOrigin.Detected => $"{Value} [Detected: {Source}]",
        PropertyOrigin.Inferred => $"{Value} [Inferred: {Source}]",
        _ => "Unavailable"
    };
}

/// <summary>
/// Structured read-only hardware profile for a connected device.
/// </summary>
public sealed record HardwareIntelligenceProfile
{
    public HardwareFieldValue Manufacturer { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue Model { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue ChipsetVendor { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue ChipsetPlatform { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue Board { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue HardwareIdentifier { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue AndroidVersion { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue SdkVersion { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public HardwareFieldValue BootloaderState { get; init; } = new("Unknown", PropertyOrigin.Unavailable, "None");
    public string UsbConnectionMode { get; init; } = "Disconnected";
    public string DriverHealth { get; init; } = "Not Scanned";
    public string DiagnosticAvailability { get; init; } = "No Device Connected";
}

/// <summary>
/// Severity level for modular read-only diagnostic checks.
/// </summary>
public enum DiagnosticSeverity
{
    Pass = 0,
    Info,
    Warning,
    Error
}

/// <summary>
/// Single diagnostic check outcome with optional actionable technician recommendation.
/// </summary>
public sealed record DiagnosticCheckItem(
    string CheckName,
    DiagnosticSeverity Severity,
    string Summary,
    string? Recommendation = null);

/// <summary>
/// Combined confidence-based identification, hardware intelligence, and diagnostic assessment.
/// </summary>
public sealed record DeviceIntelligenceResult
{
    public IdentificationConfidence Confidence { get; init; } = IdentificationConfidence.Unknown;
    public string ConfidenceReason { get; init; } = "No mobile device connected.";
    public string ResolvedBrandName { get; init; } = "Unknown";
    public HardwareIntelligenceProfile Hardware { get; init; } = new();
    public IReadOnlyList<DiagnosticCheckItem> DiagnosticChecks { get; init; } = Array.Empty<DiagnosticCheckItem>();
    public IReadOnlyList<string> MissingFields { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Conflicts { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Recommendations { get; init; } = Array.Empty<string>();

    public string ConfidenceDisplay => Confidence switch
    {
        IdentificationConfidence.Confirmed => "Confirmed",
        IdentificationConfidence.HighConfidence => "High Confidence",
        IdentificationConfidence.Partial => "Partial",
        _ => "Unknown"
    };
}
