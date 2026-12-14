using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Coordinates USB device state, refresh operations, and arrival/removal synchronization.
/// </summary>
public interface IDeviceManagerService : IDisposable
{
    /// <summary>
    /// Verified mobile servicing devices currently connected.
    /// </summary>
    IReadOnlyList<UsbDeviceInfo> ConnectedDevices { get; }

    /// <summary>
    /// All enumerated Windows USB hardware endpoints (for optional advanced diagnostics).
    /// </summary>
    IReadOnlyList<UsbDeviceInfo> AllUsbDevices { get; }
    bool IsScanning { get; }
    string? LastError { get; }
    DateTimeOffset? LastRefreshedAt { get; }

    event EventHandler? DevicesChanged;
    event EventHandler<string>? ErrorOccurred;

    Task RefreshAsync(CancellationToken cancellationToken = default);
    void StartMonitoring();
    void StopMonitoring();
}
