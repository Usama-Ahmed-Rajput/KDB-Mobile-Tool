using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Pure parsing helpers for Fastboot command outputs (`fastboot --version`, `fastboot devices`, `fastboot getvar`).
/// Handles both stdout and stderr because Fastboot commonly writes `getvar` responses to stderr.
/// </summary>
public static class FastbootParser
{
    public static string ParseVersion(string? stdout, string? stderr)
    {
        var combined = $"{stdout}\n{stderr}";
        var lines = combined.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var line in lines)
        {
            if (line.Contains("fastboot version", StringComparison.OrdinalIgnoreCase))
            {
                return line;
            }
        }

        return lines.Length > 0 ? lines[0] : "Unknown";
    }

    public static IReadOnlyList<FastbootDeviceInfo> ParseDevicesOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return Array.Empty<FastbootDeviceInfo>();
        }

        var bySerial = new Dictionary<string, FastbootDeviceInfo>(StringComparer.OrdinalIgnoreCase);
        var lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var line in lines)
        {
            var tokens = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                continue;
            }

            var serial = tokens[0].Trim();
            var mode = tokens[1].Trim();
            if (string.IsNullOrWhiteSpace(serial) ||
                !mode.Contains("fastboot", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!bySerial.ContainsKey(serial))
            {
                bySerial[serial] = new FastbootDeviceInfo
                {
                    Serial = serial,
                    Mode = mode
                };
            }
        }

        return bySerial.Values.ToList();
    }

    public static string ParseGetVarValue(string variableName, string? stdout, string? stderr)
    {
        if (string.IsNullOrWhiteSpace(variableName))
        {
            return "Unknown";
        }

        // Fastboot typically writes getvar responses to stderr, but we inspect both streams.
        var combined = $"{stderr}\n{stdout}";
        var lines = combined.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var rawLine in lines)
        {
            var line = rawLine;
            if (line.StartsWith("(bootloader)", StringComparison.OrdinalIgnoreCase))
            {
                line = line["(bootloader)".Length..].Trim();
            }

            var prefix = $"{variableName}:";
            if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                var value = line[prefix.Length..].Trim();
                return string.IsNullOrWhiteSpace(value) ? "Unknown" : value;
            }
        }

        return "Unknown";
    }

    public static string FormatUnlockedState(string? rawValue)
    {
        if (string.IsNullOrWhiteSpace(rawValue) ||
            rawValue.Equals("Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return "Unknown";
        }

        return rawValue.Trim().ToLowerInvariant() switch
        {
            "yes" or "true" or "1" => "Unlocked",
            "no" or "false" or "0" => "Locked",
            _ => rawValue.Trim()
        };
    }
}
