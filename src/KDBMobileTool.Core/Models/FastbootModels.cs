namespace KDBMobileTool.Core.Models;

/// <summary>
/// Version and availability metadata for the Fastboot executable.
/// </summary>
public sealed record FastbootVersionInfo(
    bool IsInstalled,
    string? ExecutablePath,
    string SourceDescription,
    string VersionText,
    string? ErrorMessage = null);

/// <summary>
/// Read-only bootloader and device information retrieved from Fastboot.
/// </summary>
public sealed record FastbootDeviceInfo
{
    public required string Serial { get; init; }
    public string Mode { get; init; } = "fastboot";
    public string Product { get; init; } = "Unknown";
    public string UnlockedState { get; init; } = "Unknown";
    public string CurrentSlot { get; init; } = "Unknown";
    public string SlotCount { get; init; } = "Unknown";
    public string BootloaderVersion { get; init; } = "Unknown";
    public bool HasDetails { get; init; }
}

/// <summary>
/// Standardized result of a Fastboot service operation.
/// </summary>
public sealed record FastbootOperationResult(
    bool Success,
    string Message,
    IReadOnlyList<FastbootDeviceInfo> Devices);
