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
    public string OwnerName { get; init; } = "Usama Ahmed Rajput";
    public string Version { get; init; } = "1.0.2";
    public string ThemeName { get; init; } = "Dark Graphite";
    public string AccentName { get; init; } = "Deep Emerald Green (#1E6F50)";
    public bool AutoRefreshOnUsbChange { get; set; } = true;
    public bool IncludeGenericUsbControllers { get; set; } = false;
    public bool EnableDebugLogging { get; set; } = true;
    public string? AdbExecutablePath { get; set; }
    public string? FastbootExecutablePath { get; set; }
    public string LogDirectory { get; init; } = string.Empty;
}
