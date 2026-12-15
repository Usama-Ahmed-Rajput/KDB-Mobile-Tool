using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Central registry resolving manufacturer extension modules by brand ID or connected device.
/// </summary>
public sealed class ManufacturerModuleRegistry : IManufacturerModuleRegistry
{
    private readonly Dictionary<string, IManufacturerModule> _byBrandId;

    public ManufacturerModuleRegistry(IEnumerable<IManufacturerModule> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        Modules = modules.ToList();
        _byBrandId = Modules.ToDictionary(m => m.BrandId, StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<IManufacturerModule> Modules { get; }

    public IManufacturerModule? GetByBrandId(string? brandId)
    {
        if (string.IsNullOrWhiteSpace(brandId))
        {
            return null;
        }

        return _byBrandId.TryGetValue(brandId.Trim(), out var module) ? module : null;
    }

    public IManufacturerModule ResolveForDevice(UnifiedDeviceInfo? device)
    {
        if (device is not null)
        {
            // Check specific OEM modules first (excluding 'universal' fallback).
            foreach (var module in Modules)
            {
                if (!module.BrandId.Equals("universal", StringComparison.OrdinalIgnoreCase) &&
                    module.MatchesDevice(device))
                {
                    return module;
                }
            }
        }

        return GetByBrandId("universal")
            ?? Modules.FirstOrDefault()
            ?? throw new InvalidOperationException("No manufacturer modules are registered.");
    }
}
