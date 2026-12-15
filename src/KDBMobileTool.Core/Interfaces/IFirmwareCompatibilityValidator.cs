using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Offline rule engine validating parsed firmware metadata against connected device identity.
/// </summary>
public interface IFirmwareCompatibilityValidator
{
    CompatibilityCheckResult Validate(
        FirmwarePackageMetadata? package,
        UnifiedDeviceInfo? device,
        DeviceIntelligenceResult? intelligence = null);
}
