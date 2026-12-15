namespace KDBMobileTool.Core.Models;

/// <summary>
/// Primary navigation sections in the workstation secondary toolbar.
/// </summary>
public enum NavigationSection
{
    Dashboard,
    Diagnostics,
    Adb,
    Fastboot,
    DeviceManager,
    Configuration,
    Drivers,
    Logs,
    Settings,
    About,
    BrandWorkspace
}

/// <summary>
/// Connection status of a detected USB device.
/// </summary>
public enum DeviceStatus
{
    Connected,
    Disconnected,
    Error,
    Unknown
}

/// <summary>
/// Physical or logical connection type reported for a device.
/// </summary>
public enum DeviceConnectionType
{
    Usb,
    Unknown
}

/// <summary>
/// Severity levels for structured application logging.
/// </summary>
public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error
}
