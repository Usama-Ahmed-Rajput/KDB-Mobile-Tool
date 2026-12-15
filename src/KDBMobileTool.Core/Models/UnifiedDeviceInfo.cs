namespace KDBMobileTool.Core.Models;

/// <summary>
/// Unified connection mode across Windows USB, ADB, and Fastboot transports.
/// </summary>
public enum UnifiedConnectionMode
{
    Unknown = 0,
    UsbMtp,
    Adb,
    AdbUnauthorized,
    AdbOffline,
    Fastboot,
    Recovery,
    Sideload,
    SamsungDownloadMode,
    QualcommEdl,
    MediaTekBrom,
    Disconnected
}

/// <summary>
/// Unified device state correlating Windows USB PnP, ADB, and Fastboot data without inventing unavailable fields.
/// </summary>
public sealed record UnifiedDeviceInfo
{
    public required string StableId { get; init; }
    public UsbDeviceInfo? UsbInfo { get; init; }
    public AdbDeviceInfo? AdbInfo { get; init; }
    public FastbootDeviceInfo? FastbootInfo { get; init; }
    public DriverInfo? DriverInfo { get; init; }
    public SerialPortInfo? SerialPortInfo { get; init; }
    public DeviceChipsetInfo ChipsetInfo { get; init; } = new();

    public string Manufacturer { get; init; } = "Unknown";
    public string Model { get; init; } = "Unknown";
    public string SerialNumber { get; init; } = "Unknown";
    public UnifiedConnectionMode ConnectionMode { get; init; } = UnifiedConnectionMode.Unknown;
    public DeviceStatus ConnectionStatus { get; init; } = DeviceStatus.Connected;

    public DateTimeOffset FirstDetectedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset LastUpdatedAt { get; init; } = DateTimeOffset.Now;

    public string ConnectionModeDisplay => ConnectionMode switch
    {
        UnifiedConnectionMode.UsbMtp => "USB / MTP",
        UnifiedConnectionMode.Adb => "ADB",
        UnifiedConnectionMode.AdbUnauthorized => "ADB Unauthorized",
        UnifiedConnectionMode.AdbOffline => "ADB Offline",
        UnifiedConnectionMode.Fastboot => "Fastboot / Bootloader",
        UnifiedConnectionMode.Recovery => "Recovery",
        UnifiedConnectionMode.Sideload => "Sideload",
        UnifiedConnectionMode.SamsungDownloadMode => "Samsung Download Mode",
        UnifiedConnectionMode.QualcommEdl => "Qualcomm EDL (9008)",
        UnifiedConnectionMode.MediaTekBrom => "MediaTek BROM / Preloader",
        UnifiedConnectionMode.Disconnected => "Disconnected",
        _ => "Unknown"
    };

    public string ChipsetDisplay => ChipsetInfo.DisplaySummary;

    public string ComPortDisplay => SerialPortInfo is not null
        ? $"{SerialPortInfo.PortName} ({SerialPortInfo.Description})"
        : ChipsetInfo.SerialPortName != "None"
            ? ChipsetInfo.SerialPortName
            : "None";

    public string UsbStatusDisplay =>
        UsbInfo is not null ? UsbInfo.Status.ToString() : "Not Detected";

    public string AdbStatusDisplay => AdbInfo is null
        ? "Not Active"
        : AdbInfo.State switch
        {
            AdbDeviceState.Device => "Authorized",
            AdbDeviceState.Unauthorized => "Unauthorized",
            AdbDeviceState.Offline => "Offline",
            AdbDeviceState.Recovery => "Recovery",
            AdbDeviceState.Sideload => "Sideload",
            _ => "Unknown"
        };

    public string FastbootStatusDisplay => FastbootInfo is null
        ? "Not Active"
        : FastbootInfo.UnlockedState != "Unknown"
            ? $"Fastboot ({FastbootInfo.UnlockedState})"
            : "Fastboot";

    public string DriverHealthDisplay => DriverInfo is null
        ? "Not Scanned"
        : DriverInfo.Status.StatusText;

    public string DisplayName
    {
        get
        {
            if (Model != "Unknown" && Manufacturer != "Unknown")
            {
                return $"{Manufacturer} {Model}";
            }

            if (Model != "Unknown")
            {
                return Model;
            }

            if (UsbInfo is not null && UsbInfo.Name != "Unknown")
            {
                return UsbInfo.Name;
            }

            return SerialNumber != "Unknown" ? SerialNumber : StableId;
        }
    }

    public string LastUpdatedDisplay => LastUpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
}
