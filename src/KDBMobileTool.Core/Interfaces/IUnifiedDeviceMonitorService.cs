using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Event-driven coordinator that correlates Windows USB PnP, ADB, and Fastboot into a single unified device list.
/// </summary>
public interface IUnifiedDeviceMonitorService : IDisposable
{
    IReadOnlyList<UnifiedDeviceInfo> Devices { get; }
    bool IsRefreshing { get; }
    string? LastError { get; }
    DateTimeOffset? LastUpdatedAt { get; }

    event EventHandler? DevicesChanged;
    event EventHandler<string>? ErrorOccurred;

    void Start();
    void Stop();
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
