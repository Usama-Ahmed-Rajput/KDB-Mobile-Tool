using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Validates offline firmware package metadata against connected device identity.
/// Never claims compatibility when device identity or hardware metadata is unknown or manufacturer-only.
/// </summary>
public sealed class FirmwareCompatibilityValidator : IFirmwareCompatibilityValidator
{
    public CompatibilityCheckResult Validate(
        FirmwarePackageMetadata? package,
        UnifiedDeviceInfo? device,
        DeviceIntelligenceResult? intelligence = null)
    {
        if (package is null || !package.IsValidPackage)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.InsufficientData,
                Explanation = package is null
                    ? "No firmware package has been inspected."
                    : "Selected firmware package failed validation or is unsupported.",
                MissingFields = ["Valid Firmware Package"]
            };
        }

        if (device is null || device.ConnectionMode == UnifiedConnectionMode.Disconnected)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.InsufficientData,
                Explanation = "No mobile device is connected to validate against this firmware package.",
                MissingFields = ["Connected Device"]
            };
        }

        var matched = new List<string>();
        var mismatched = new List<string>();
        var missing = new List<string>();

        // 1. Manufacturer comparison
        var deviceMfg = intelligence?.Hardware.Manufacturer.Origin != PropertyOrigin.Unavailable &&
                        intelligence?.Hardware.Manufacturer.Value is not null
            ? intelligence.Hardware.Manufacturer.Value
            : device.Manufacturer;

        if (IsKnown(package.Manufacturer) && IsKnown(deviceMfg))
        {
            if (MatchesToken(package.Manufacturer, deviceMfg))
            {
                matched.Add($"Manufacturer ({deviceMfg})");
            }
            else
            {
                mismatched.Add($"Manufacturer: package '{package.Manufacturer}' vs device '{deviceMfg}'");
            }
        }
        else
        {
            missing.Add("Manufacturer");
        }

        // 2. Model / Codename comparison
        var deviceCodename = device.AdbInfo?.DeviceCodename ?? "Unknown";
        var deviceProduct = device.FastbootInfo?.Product ?? "Unknown";
        var deviceModel = device.Model;

        var hardwareMatchFound = false;
        if (IsKnown(package.Codename) || IsKnown(package.Model))
        {
            var pkgTarget = IsKnown(package.Codename) ? package.Codename : package.Model;
            var deviceCandidates = new[] { deviceCodename, deviceProduct, deviceModel }
                .Where(IsKnown)
                .ToList();

            if (deviceCandidates.Count == 0)
            {
                missing.Add("Device Model / Codename");
            }
            else if (deviceCandidates.Any(c => MatchesToken(pkgTarget, c)))
            {
                matched.Add($"Model/Codename ({pkgTarget})");
                hardwareMatchFound = true;
            }
            else
            {
                mismatched.Add($"Model/Codename: package '{pkgTarget}' vs device '{string.Join(" / ", deviceCandidates)}'");
            }
        }
        else
        {
            missing.Add("Package Model / Codename");
        }

        // 3. Board / Platform comparison
        var deviceBoard = device.ChipsetInfo.Board;
        var devicePlatform = device.ChipsetInfo.Platform;
        var deviceVendor = device.ChipsetInfo.Vendor;

        if (IsKnown(package.Board))
        {
            var boardCandidates = new[] { deviceBoard, devicePlatform, deviceProduct, deviceCodename }
                .Where(IsKnown)
                .ToList();

            if (boardCandidates.Count == 0)
            {
                missing.Add("Device Board");
            }
            else if (boardCandidates.Any(c => MatchesToken(package.Board, c)))
            {
                matched.Add($"Board ({package.Board})");
                hardwareMatchFound = true;
            }
            else
            {
                mismatched.Add($"Board: package '{package.Board}' vs device '{string.Join(" / ", boardCandidates)}'");
            }
        }

        if (IsKnown(package.Platform) && IsKnown(deviceVendor))
        {
            if (MatchesToken(package.Platform, deviceVendor))
            {
                matched.Add($"Chipset Vendor ({package.Platform})");
            }
            else
            {
                mismatched.Add($"Chipset Platform: package '{package.Platform}' vs device '{deviceVendor}'");
            }
        }

        // Evaluate verdict
        if (mismatched.Count > 0)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.Incompatible,
                Explanation = $"Incompatible firmware: {string.Join("; ", mismatched)}.",
                MatchedFields = matched,
                MismatchedFields = mismatched,
                MissingFields = missing
            };
        }

        if (!hardwareMatchFound)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.InsufficientData,
                Explanation = matched.Count > 0
                    ? "Manufacturer-only or non-specific match is insufficient to confirm firmware compatibility."
                    : "Insufficient device or package hardware identifiers to verify compatibility.",
                MatchedFields = matched,
                MissingFields = missing
            };
        }

        if (missing.Count > 0 || intelligence?.Confidence == IdentificationConfidence.Partial)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.Warning,
                Explanation = $"Partial match ({string.Join(", ", matched)}), but some fields could not be verified ({string.Join(", ", missing)}).",
                MatchedFields = matched,
                MissingFields = missing
            };
        }

        return new CompatibilityCheckResult
        {
            Verdict = CompatibilityVerdict.Compatible,
            Explanation = $"Verified match on {string.Join(", ", matched)}. Firmware flashing remains disabled in Phase 3.4.",
            MatchedFields = matched
        };
    }

    private static bool IsKnown(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        !value.Equals("Unknown", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesToken(string left, string right)
    {
        var a = left.Trim();
        var b = right.Trim();
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) ||
               a.Contains(b, StringComparison.OrdinalIgnoreCase) ||
               b.Contains(a, StringComparison.OrdinalIgnoreCase);
    }
}
