namespace KDBMobileTool.Core.Models;

/// <summary>
/// Read-only chipset and bootloader identity derived strictly from verified ADB, Fastboot, or Windows PnP data.
/// </summary>
public sealed record DeviceChipsetInfo
{
    public string Vendor { get; init; } = "Unknown";
    public string Platform { get; init; } = "Unknown";
    public string Board { get; init; } = "Unknown";
    public string BootloaderState { get; init; } = "Unknown";
    public string SerialPortName { get; init; } = "None";
    public string Source { get; init; } = "Unavailable";

    public string DisplaySummary
    {
        get
        {
            if (Vendor == "Unknown" && Platform == "Unknown" && Board == "Unknown")
            {
                return SerialPortName != "None" ? $"Port: {SerialPortName}" : "Unknown";
            }

            var parts = new List<string>(3);
            if (Vendor != "Unknown")
            {
                parts.Add(Vendor);
            }

            if (Platform != "Unknown")
            {
                parts.Add(Platform);
            }
            else if (Board != "Unknown")
            {
                parts.Add(Board);
            }

            if (SerialPortName != "None")
            {
                parts.Add($"({SerialPortName})");
            }

            return string.Join(" ", parts);
        }
    }
}
