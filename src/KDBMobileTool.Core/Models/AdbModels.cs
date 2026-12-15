namespace KDBMobileTool.Core.Models;

/// <summary>
/// Connection/authorization states reported by ADB.
/// </summary>
public enum AdbDeviceState
{
    Device,
    Unauthorized,
    Offline,
    Recovery,
    Sideload,
    Unknown
}

/// <summary>
/// Result of locating a platform-tools executable (e.g. adb.exe).
/// </summary>
public sealed record PlatformToolLocation(
    bool IsFound,
    string? ExecutablePath,
    string SourceDescription);

/// <summary>
/// Version and availability metadata for the ADB executable.
/// </summary>
public sealed record AdbVersionInfo(
    bool IsInstalled,
    string? ExecutablePath,
    string SourceDescription,
    string VersionText,
    string? ErrorMessage = null);

/// <summary>
/// Read-only device information retrieved from ADB.
/// Unauthorized/offline devices are never marked as authorized.
/// </summary>
public sealed record AdbDeviceInfo
{
    public required string Serial { get; init; }
    public AdbDeviceState State { get; init; } = AdbDeviceState.Unknown;
    public string Manufacturer { get; init; } = "Unknown";
    public string Model { get; init; } = "Unknown";
    public string DeviceCodename { get; init; } = "Unknown";
    public string AndroidVersion { get; init; } = "Unknown";
    public string SdkVersion { get; init; } = "Unknown";
    public string BoardPlatform { get; init; } = "Unknown";
    public string Hardware { get; init; } = "Unknown";
    public string BootHardware { get; init; } = "Unknown";
    public string? TransportId { get; init; }

    public bool IsAuthorized => State == AdbDeviceState.Device;

    public string AuthorizationStatusDisplay => State switch
    {
        AdbDeviceState.Device => "Authorized",
        AdbDeviceState.Unauthorized => "Unauthorized (Accept RSA Prompt)",
        AdbDeviceState.Offline => "Offline",
        AdbDeviceState.Recovery => "Recovery Mode",
        AdbDeviceState.Sideload => "Sideload Mode",
        _ => "Unknown"
    };
}

/// <summary>
/// Standardized result of an ADB service operation.
/// </summary>
public sealed record AdbOperationResult(
    bool Success,
    string Message,
    IReadOnlyList<AdbDeviceInfo> Devices,
    bool IsServerRunning = false);
