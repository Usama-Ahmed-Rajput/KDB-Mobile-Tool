namespace KDBMobileTool.Core.Models;

/// <summary>
/// Supported offline read-only firmware package formats.
/// </summary>
public enum FirmwarePackageFormat
{
    Unknown = 0,
    AndroidFastbootZip,
    AndroidOtaZip,
    SamsungTarMd5,
    QualcommXml,
    MediaTekScatter
}

/// <summary>
/// Validation issue discovered during offline firmware package inspection.
/// </summary>
public sealed record FirmwareValidationIssue(
    string Code,
    string Severity,
    string Message);

/// <summary>
/// Read-only metadata extracted from an offline firmware package.
/// </summary>
public sealed record FirmwarePackageMetadata
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public long FileSizeBytes { get; init; }
    public FirmwarePackageFormat Format { get; init; } = FirmwarePackageFormat.Unknown;
    public string Manufacturer { get; init; } = "Unknown";
    public string Model { get; init; } = "Unknown";
    public string Board { get; init; } = "Unknown";
    public string Platform { get; init; } = "Unknown";
    public string Codename { get; init; } = "Unknown";
    public string BuildVersion { get; init; } = "Unknown";
    public string AndroidVersion { get; init; } = "Unknown";
    public string SecurityPatchLevel { get; init; } = "Unknown";
    public string BuildFingerprint { get; init; } = "Unknown";
    public string BuildNumber { get; init; } = "Unknown";
    public string Region { get; init; } = "Unknown";
    public int EntryCount { get; init; }
    public string IntegrityStatus { get; init; } = "Unverified";
    public bool IsValidPackage { get; init; }
    public IReadOnlyList<string> DetectedImages { get; init; } = Array.Empty<string>();
    public IReadOnlyList<FirmwareValidationIssue> Issues { get; init; } = Array.Empty<FirmwareValidationIssue>();
    public IReadOnlyDictionary<string, PropertyOrigin> FieldOrigins { get; init; } = new Dictionary<string, PropertyOrigin>();
    public IReadOnlyDictionary<string, string> RawProperties { get; init; } = new Dictionary<string, string>();

    public string FormatDisplay => Format switch
    {
        FirmwarePackageFormat.AndroidFastbootZip => "Android Fastboot ZIP",
        FirmwarePackageFormat.AndroidOtaZip => "Android OTA ZIP",
        FirmwarePackageFormat.SamsungTarMd5 => "Samsung TAR.MD5",
        FirmwarePackageFormat.QualcommXml => "Qualcomm XML (rawprogram/patch)",
        FirmwarePackageFormat.MediaTekScatter => "MediaTek Scatter",
        _ => "Unsupported / Unknown"
    };

    public string BoardOrPlatformDisplay =>
        Platform != "Unknown" && Board != "Unknown"
            ? $"{Platform} / {Board}"
            : Platform != "Unknown"
                ? Platform
                : Board;
}

/// <summary>
/// Compatibility verdict comparing offline firmware metadata against a connected device.
/// </summary>
public enum CompatibilityVerdict
{
    InsufficientData = 0,
    Compatible,
    Warning,
    Incompatible
}

/// <summary>
/// Structured explanation of firmware-to-device compatibility validation.
/// </summary>
public sealed record CompatibilityCheckResult
{
    public CompatibilityVerdict Verdict { get; init; } = CompatibilityVerdict.InsufficientData;
    public int MatchScore { get; init; }
    public required string Explanation { get; init; }
    public IReadOnlyList<string> MatchedFields { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MismatchedFields { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> ConflictingProperties { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> MissingFields { get; init; } = Array.Empty<string>();

    public string ScoreDisplay => $"{MatchScore}%";

    public string VerdictDisplay => Verdict switch
    {
        CompatibilityVerdict.Compatible => "Compatible",
        CompatibilityVerdict.Warning => "Warning (Partial Match)",
        CompatibilityVerdict.Incompatible => "Incompatible",
        _ => "Insufficient Data"
    };
}
