namespace KDBMobileTool.Core.Models;

/// <summary>
/// Outcome status for an individual servicing preflight guardrail check.
/// </summary>
public enum PreflightGateStatus
{
    Blocked = 0,
    Warning,
    Passed
}

/// <summary>
/// Single deterministic preflight guardrail check result.
/// </summary>
public sealed record PreflightGateCheck(
    string GateId,
    string Name,
    PreflightGateStatus Status,
    string Summary,
    string? Remediation = null)
{
    public string StatusBadge => Status.ToString();
}

/// <summary>
/// Input request for evaluating servicing preflight guardrails.
/// </summary>
public sealed record ServicingPreflightRequest(
    string OperationName,
    UnifiedDeviceInfo? TargetDevice,
    DeviceIntelligenceResult? Intelligence = null,
    FirmwarePackageMetadata? Firmware = null,
    CompatibilityCheckResult? Compatibility = null,
    bool IsReadOnlyOperation = true);

/// <summary>
/// Aggregated preflight decision locking device identity and gating execution.
/// </summary>
public sealed record ServicingPreflightResult
{
    public bool CanProceed { get; init; }
    public PreflightGateStatus OverallStatus { get; init; } = PreflightGateStatus.Blocked;
    public string LockedDeviceStableId { get; init; } = "None";
    public string LockedDeviceSerial { get; init; } = "Unknown";
    public IReadOnlyList<PreflightGateCheck> Gates { get; init; } = Array.Empty<PreflightGateCheck>();
    public string Summary { get; init; } = "Preflight check not run.";
    public DateTimeOffset EvaluatedAt { get; init; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Sanitized local audit trail entry for preflight evaluations.
/// </summary>
public sealed record ServicingAuditEntry(
    string AuditId,
    DateTimeOffset Timestamp,
    string OperationName,
    string DeviceStableId,
    string DeviceSummary,
    PreflightGateStatus Outcome,
    string Summary);
