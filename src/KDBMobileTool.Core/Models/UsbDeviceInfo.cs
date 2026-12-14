namespace KDBMobileTool.Core.Models;

/// <summary>
/// Represents a USB device enumerated from the Windows host.
/// Only properties actually reported by Windows are populated; unavailable fields default to "Unknown".
/// </summary>
public sealed record UsbDeviceInfo
{
    public required string DeviceId { get; init; }
    public string Name { get; init; } = "Unknown";
    public string Manufacturer { get; init; } = "Unknown";
    public string HardwareId { get; init; } = "Unknown";
    public string PnpClass { get; init; } = "Unknown";
    public string Service { get; init; } = "Unknown";
    public string? VendorId { get; init; }
    public string? ProductId { get; init; }
    public DeviceStatus Status { get; init; } = DeviceStatus.Connected;
    public DeviceConnectionType ConnectionType { get; init; } = DeviceConnectionType.Usb;
    public DateTimeOffset DetectedAt { get; init; } = DateTimeOffset.Now;

    public string VidPidDisplay =>
        !string.IsNullOrWhiteSpace(VendorId) && !string.IsNullOrWhiteSpace(ProductId)
            ? $"VID_{VendorId} / PID_{ProductId}"
            : "Unknown";

    public string DetectedAtDisplay => DetectedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
