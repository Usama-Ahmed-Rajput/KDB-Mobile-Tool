using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Pure parsing helpers for ADB command outputs (`adb version`, `adb devices -l`, `getprop`).
/// </summary>
public static class AdbParser
{
    public static string ParseVersion(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return "Unknown";
        }

        var lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var line in lines)
        {
            if (line.StartsWith("Android Debug Bridge version", StringComparison.OrdinalIgnoreCase))
            {
                return line;
            }
        }

        return lines.Length > 0 ? lines[0] : "Unknown";
    }

    public static IReadOnlyList<AdbDeviceInfo> ParseDevicesOutput(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return Array.Empty<AdbDeviceInfo>();
        }

        var bySerial = new Dictionary<string, AdbDeviceInfo>(StringComparer.OrdinalIgnoreCase);
        var lines = stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var line in lines)
        {
            if (line.StartsWith("List of devices attached", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var tokens = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2)
            {
                continue;
            }

            var serial = tokens[0].Trim();
            if (string.IsNullOrWhiteSpace(serial))
            {
                continue;
            }

            var state = ParseState(tokens[1]);
            var model = "Unknown";
            var codename = "Unknown";
            string? transportId = null;

            for (var i = 2; i < tokens.Length; i++)
            {
                var token = tokens[i];
                if (token.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                {
                    model = NormalizeTokenValue(token["model:".Length..].Replace('_', ' '));
                }
                else if (token.StartsWith("device:", StringComparison.OrdinalIgnoreCase))
                {
                    codename = NormalizeTokenValue(token["device:".Length..]);
                }
                else if (token.StartsWith("transport_id:", StringComparison.OrdinalIgnoreCase))
                {
                    transportId = token["transport_id:".Length..].Trim();
                }
            }

            var candidate = new AdbDeviceInfo
            {
                Serial = serial,
                State = state,
                Model = model,
                DeviceCodename = codename,
                TransportId = transportId
            };

            // Deduplicate by serial; prefer authorized entry if duplicate appears.
            if (!bySerial.TryGetValue(serial, out var existing) ||
                (!existing.IsAuthorized && candidate.IsAuthorized))
            {
                bySerial[serial] = candidate;
            }
        }

        return bySerial.Values.ToList();
    }

    public static AdbDeviceState ParseState(string? rawState)
    {
        if (string.IsNullOrWhiteSpace(rawState))
        {
            return AdbDeviceState.Unknown;
        }

        return rawState.Trim().ToLowerInvariant() switch
        {
            "device" => AdbDeviceState.Device,
            "unauthorized" => AdbDeviceState.Unauthorized,
            "offline" => AdbDeviceState.Offline,
            "recovery" => AdbDeviceState.Recovery,
            "sideload" => AdbDeviceState.Sideload,
            _ => AdbDeviceState.Unknown
        };
    }

    public static string NormalizePropertyValue(string? stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return "Unknown";
        }

        var trimmed = stdout.Trim();
        return string.IsNullOrWhiteSpace(trimmed) ? "Unknown" : trimmed;
    }

    private static string NormalizeTokenValue(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "Unknown" : value.Trim();
}
