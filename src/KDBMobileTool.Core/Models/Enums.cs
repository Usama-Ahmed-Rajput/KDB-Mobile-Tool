namespace KDBMobileTool.Core.Models;

/// <summary>
/// Primary navigation sections in the application sidebar.
/// </summary>
public enum NavigationSection
{
    Dashboard,
    DeviceManager,
    Logs,
    Settings,
    About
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
