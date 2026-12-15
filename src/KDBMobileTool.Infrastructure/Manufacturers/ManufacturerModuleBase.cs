using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Manufacturers;

/// <summary>
/// Shared base class for modular manufacturer extensions, avoiding duplicated matching and capability logic.
/// </summary>
public abstract class ManufacturerModuleBase : IManufacturerModule
{
    private readonly IReadOnlyList<string> _vendorIds;
    private readonly IReadOnlyList<string> _keywords;

    protected ManufacturerModuleBase(
        string brandId,
        string displayName,
        IReadOnlyList<string> supportedDeviceFamilies,
        IReadOnlyList<ManufacturerProtocolSupport> supportedProtocols,
        IReadOnlyList<ManufacturerCapability> capabilities,
        IReadOnlyList<string>? vendorIds = null,
        IReadOnlyList<string>? keywords = null)
    {
        BrandId = brandId;
        DisplayName = displayName;
        SupportedDeviceFamilies = supportedDeviceFamilies;
        SupportedProtocols = supportedProtocols;
        Capabilities = capabilities;
        _vendorIds = vendorIds ?? Array.Empty<string>();
        _keywords = keywords ?? Array.Empty<string>();
    }

    public string BrandId { get; }
    public string DisplayName { get; }
    public IReadOnlyList<string> SupportedDeviceFamilies { get; }
    public IReadOnlyList<ManufacturerProtocolSupport> SupportedProtocols { get; }
    public IReadOnlyList<ManufacturerCapability> Capabilities { get; }

    public virtual bool MatchesDevice(UnifiedDeviceInfo? device)
    {
        if (device is null)
        {
            return false;
        }

        if (device.UsbInfo?.VendorId is not null &&
            _vendorIds.Any(v => v.Equals(device.UsbInfo.VendorId, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var combined = $"{device.Manufacturer} {device.Model} {device.UsbInfo?.Name} {device.DriverInfo?.OemCategory}";
        return _keywords.Any(k => combined.Contains(k, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<ManufacturerCapability> GetAvailableCapabilitiesForDevice(UnifiedDeviceInfo? device)
    {
        if (device is null)
        {
            return Array.Empty<ManufacturerCapability>();
        }

        return Capabilities
            .Where(c => c.IsActionAvailable &&
                        (c.RequiredConnectionMode is null || c.RequiredConnectionMode == device.ConnectionMode))
            .ToList();
    }

    protected static ManufacturerCapability ReadUsbAndDriverCapability(string brand) =>
        new(
            Id: "diag.usb_driver",
            Name: "USB & Driver Health Check",
            Description: $"Inspect Windows USB PnP status and signed driver health for {brand} interfaces.",
            SupportLevel: ProtocolSupportLevel.Supported,
            RequiredProtocol: ServicingProtocol.UsbPnp,
            RequiredConnectionMode: null,
            IsReadOnly: true);

    protected static ManufacturerCapability ReadAdbPropertiesCapability() =>
        new(
            Id: "diag.adb_props",
            Name: "Read ADB Device Properties",
            Description: "Query manufacturer, model, codename, Android version, and SDK via allowlisted ADB getprop.",
            SupportLevel: ProtocolSupportLevel.ReadOnly,
            RequiredProtocol: ServicingProtocol.Adb,
            RequiredConnectionMode: UnifiedConnectionMode.Adb,
            IsReadOnly: true);

    protected static ManufacturerCapability ReadFastbootVarsCapability() =>
        new(
            Id: "diag.fastboot_vars",
            Name: "Read Fastboot Bootloader Variables",
            Description: "Query product, unlocked state, current-slot, slot-count, and bootloader version via Fastboot getvar.",
            SupportLevel: ProtocolSupportLevel.ReadOnly,
            RequiredProtocol: ServicingProtocol.Fastboot,
            RequiredConnectionMode: UnifiedConnectionMode.Fastboot,
            IsReadOnly: true);

    protected static ManufacturerCapability FutureFirmwareFlashCapability(string detail) =>
        new(
            Id: "future.firmware_flash",
            Name: "Authorized Firmware Flashing",
            Description: detail,
            SupportLevel: ProtocolSupportLevel.FuturePhase,
            RequiredProtocol: ServicingProtocol.Fastboot,
            IsReadOnly: false,
            UnavailableReason: "Scheduled for Phase 3+ with explicit package validation and confirmation.");
}
