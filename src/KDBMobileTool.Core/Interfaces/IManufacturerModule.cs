using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Modular extension contract for a specific mobile manufacturer workspace.
/// </summary>
public interface IManufacturerModule
{
    string BrandId { get; }
    string DisplayName { get; }
    IReadOnlyList<string> SupportedDeviceFamilies { get; }
    IReadOnlyList<ManufacturerProtocolSupport> SupportedProtocols { get; }
    IReadOnlyList<ManufacturerCapability> Capabilities { get; }

    bool MatchesDevice(UnifiedDeviceInfo? device);
    IReadOnlyList<ManufacturerCapability> GetAvailableCapabilitiesForDevice(UnifiedDeviceInfo? device);
}

/// <summary>
/// Registry of all manufacturer modules resolved via dependency injection.
/// </summary>
public interface IManufacturerModuleRegistry
{
    IReadOnlyList<IManufacturerModule> Modules { get; }
    IManufacturerModule? GetByBrandId(string? brandId);
    IManufacturerModule ResolveForDevice(UnifiedDeviceInfo? device);
}
