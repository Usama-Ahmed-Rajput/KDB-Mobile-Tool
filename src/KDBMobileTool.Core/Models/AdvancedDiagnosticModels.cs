namespace KDBMobileTool.Core.Models;

/// <summary>
/// Severity levels for modular Phase 3.3 technician diagnostic rules.
/// </summary>
public enum DiagnosticRuleSeverity
{
    Information = 0,
    Warning,
    Error,
    Critical
}

/// <summary>
/// Overall health classification for a diagnostic session.
/// </summary>
public enum OverallDeviceHealth
{
    Unknown = 0,
    Healthy,
    Warning,
    Critical,
    Disconnected
}

/// <summary>
/// Single deterministic read-only diagnostic rule finding.
/// </summary>
public sealed record DiagnosticRuleResult
{
    public required string CheckId { get; init; }
    public required string Category { get; init; }
    public DiagnosticRuleSeverity Severity { get; init; } = DiagnosticRuleSeverity.Information;
    public required string Description { get; init; }
    public required string Evidence { get; init; }
    public required string RecommendedAction { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    public string DeviceId { get; init; } = "Workstation";

    public string SeverityDisplay => Severity.ToString();
    public string TimestampDisplay => Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}

/// <summary>
/// Persisted summary of a completed read-only diagnostic session.
/// </summary>
public sealed record DiagnosticSessionSummary
{
    public string SessionId { get; init; } = Guid.NewGuid().ToString("N");
    public string DeviceStableId { get; init; } = "Workstation";
    public string DeviceDisplayName { get; init; } = "No Device Connected";
    public string Manufacturer { get; init; } = "Unknown";
    public string ConnectionMode { get; init; } = "Disconnected";
    public OverallDeviceHealth OverallHealth { get; init; } = OverallDeviceHealth.Unknown;
    public IdentificationConfidence Confidence { get; init; } = IdentificationConfidence.Unknown;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    public int InfoCount { get; init; }
    public int WarningCount { get; init; }
    public int ErrorCount { get; init; }
    public int CriticalCount { get; init; }
    public string SummaryText { get; init; } = string.Empty;
    public IReadOnlyList<DiagnosticRuleResult> Findings { get; init; } = Array.Empty<DiagnosticRuleResult>();
    public IReadOnlyList<string> Recommendations { get; init; } = Array.Empty<string>();

    public string TimestampDisplay => Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
    public string OverallHealthDisplay => OverallHealth.ToString();
}
