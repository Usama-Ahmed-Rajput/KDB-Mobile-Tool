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
        var conflicts = new List<string>();
        var missing = new List<string>();

        if (intelligence?.Conflicts.Count > 0)
        {
            conflicts.AddRange(intelligence.Conflicts);
        }

        foreach (var issue in package.Issues.Where(i => i.Code == "CONFLICTING_METADATA"))
        {
            conflicts.Add(issue.Message);
        }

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

        // 4. Region comparison (when reported by both package and device)
        if (IsKnown(package.Region))
        {
            var deviceRegion = device.AdbInfo?.DeviceCodename is not null &&
                               package.RawProperties.TryGetValue("device-region", out var dr) &&
                               IsKnown(dr)
                ? dr
                : "Unknown";

            if (IsKnown(deviceRegion))
            {
                if (MatchesToken(package.Region, deviceRegion))
                {
                    matched.Add($"Region ({package.Region})");
                }
                else
                {
                    mismatched.Add($"Region: package '{package.Region}' vs device '{deviceRegion}'");
                }
            }
            else
            {
                missing.Add("Device Region");
            }
        }

        var score = ComputeMatchScore(matched.Count, mismatched.Count, missing.Count, conflicts.Count, hardwareMatchFound);

        // Evaluate verdict
        if (mismatched.Count > 0)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.Incompatible,
                MatchScore = score,
                Explanation = $"Incompatible firmware: {string.Join("; ", mismatched)}.",
                MatchedFields = matched,
                MismatchedFields = mismatched,
                ConflictingProperties = conflicts,
                MissingFields = missing
            };
        }

        if (!hardwareMatchFound)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.InsufficientData,
                MatchScore = score,
                Explanation = matched.Count > 0
                    ? "Manufacturer-only or non-specific match is insufficient to confirm firmware compatibility."
                    : "Insufficient device or package hardware identifiers to verify compatibility.",
                MatchedFields = matched,
                ConflictingProperties = conflicts,
                MissingFields = missing
            };
        }

        if (conflicts.Count > 0 || missing.Count > 0 || intelligence?.Confidence == IdentificationConfidence.Partial)
        {
            return new CompatibilityCheckResult
            {
                Verdict = CompatibilityVerdict.Warning,
                MatchScore = score,
                Explanation = conflicts.Count > 0
                    ? $"Partial/conflicted match ({string.Join(", ", matched)}): {string.Join("; ", conflicts)}."
                    : $"Partial match ({string.Join(", ", matched)}), but some fields could not be verified ({string.Join(", ", missing)}).",
                MatchedFields = matched,
                ConflictingProperties = conflicts,
                MissingFields = missing
            };
        }

        return new CompatibilityCheckResult
        {
            Verdict = CompatibilityVerdict.Compatible,
            MatchScore = score,
            Explanation = $"Verified match on {string.Join(", ", matched)}. Firmware flashing remains disabled in Phase 3.5.",
            MatchedFields = matched
        };
    }

    private static int ComputeMatchScore(
        int matchedCount,
        int mismatchedCount,
        int missingCount,
        int conflictCount,
        bool hardwareMatchFound)
    {
        if (mismatchedCount > 0)
        {
            return 0;
        }

        if (!hardwareMatchFound)
        {
            return matchedCount > 0 ? 25 : 0;
        }

        var score = 60 + Math.Min(40, matchedCount * 15) - (missingCount * 10) - (conflictCount * 20);
        return Math.Clamp(score, 10, 100);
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
