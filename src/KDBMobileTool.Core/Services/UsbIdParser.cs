using System.Text.RegularExpressions;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Extracts standard USB Vendor ID (VID) and Product ID (PID) tokens from Windows PnP identifiers.
/// </summary>
public static partial class UsbIdParser
{
    [GeneratedRegex(@"VID_([0-9A-Fa-f]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex VidRegex();

    [GeneratedRegex(@"PID_([0-9A-Fa-f]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex PidRegex();

    public static (string? VendorId, string? ProductId) ExtractVidPid(string? identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
        {
            return (null, null);
        }

        var vidMatch = VidRegex().Match(identifier);
        var pidMatch = PidRegex().Match(identifier);

        return (
            vidMatch.Success ? vidMatch.Groups[1].Value.ToUpperInvariant() : null,
            pidMatch.Success ? pidMatch.Groups[1].Value.ToUpperInvariant() : null
        );
    }

    public static string NormalizeOrUnknown(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Trim();
}
