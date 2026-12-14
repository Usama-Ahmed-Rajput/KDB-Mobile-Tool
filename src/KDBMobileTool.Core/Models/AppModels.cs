namespace KDBMobileTool.Core.Models;

/// <summary>
/// Represents a single structured application log entry.
/// </summary>
public sealed record LogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Category,
    string Message,
    string? ExceptionSummary = null)
{
    public string TimestampDisplay => Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff");
}

/// <summary>
/// Represents the readiness/status of a future servicing protocol boundary (e.g. ADB, Fastboot).
/// </summary>
public sealed record ProtocolStatusInfo(
    string ProtocolName,
    string State,
    string Detail,
    bool IsConfigured);

/// <summary>
/// Application configuration and metadata exposed to Settings and About views.
/// </summary>
public sealed class AppSettings
{
    public string ProductName { get; init; } = "KDB MOBILE TOOL";
    public string BrandName { get; init; } = "KDB";
    public string Version { get; init; } = "1.0.0-phase1";
    public string ThemeName { get; init; } = "Dark Charcoal";
    public string AccentName { get; init; } = "Forest Green (#2E7D5B)";
    public bool AutoRefreshOnUsbChange { get; set; } = true;
    public bool IncludeGenericUsbControllers { get; set; } = false;
    public string LogDirectory { get; init; } = string.Empty;
}
