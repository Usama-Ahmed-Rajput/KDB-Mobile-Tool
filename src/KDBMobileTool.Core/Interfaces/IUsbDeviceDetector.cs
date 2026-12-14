using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Platform abstraction for enumerating USB devices and monitoring arrival/removal events.
/// </summary>
public interface IUsbDeviceDetector : IDisposable
{
    event EventHandler<UsbDeviceInfo>? DeviceArrived;
    event EventHandler<string>? DeviceRemoved;
    event EventHandler<string>? DetectionError;

    Task<IReadOnlyList<UsbDeviceInfo>> EnumerateDevicesAsync(
        bool includeGenericHubs,
        CancellationToken cancellationToken = default);

    void StartMonitoring();
    void StopMonitoring();
}
