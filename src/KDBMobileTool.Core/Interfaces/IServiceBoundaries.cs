using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Service boundary for future ADB integration (Phase 2+).
/// Phase 1 provides status reporting without executing external commands or hardcoding paths.
/// </summary>
public interface IAdbService
{
    Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Service boundary for future Fastboot integration (Phase 2+).
/// Phase 1 provides status reporting without executing external commands or hardcoding paths.
/// </summary>
public interface IFastbootService
{
    Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Abstracts UI thread dispatching so ViewModels remain unit-testable without a WPF Application instance.
/// </summary>
public interface IDispatcherService
{
    void Invoke(Action action);
}

/// <summary>
/// Provides application settings, metadata, and persistence operations.
/// </summary>
public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsFilePath { get; }
    bool TrySave(out string? errorMessage);
    void Reload();
}
