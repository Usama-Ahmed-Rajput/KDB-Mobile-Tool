using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Coordinates USB device state, refresh operations, and arrival/removal synchronization.
/// </summary>
public interface IDeviceManagerService : IDisposable
{
    IReadOnlyList<UsbDeviceInfo> ConnectedDevices { get; }
    bool IsScanning { get; }
    string? LastError { get; }
    DateTimeOffset? LastRefreshedAt { get; }

    event EventHandler? DevicesChanged;
    event EventHandler<string>? ErrorOccurred;

    Task RefreshAsync(CancellationToken cancellationToken = default);
    void StartMonitoring();
    void StopMonitoring();
}
