using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Service boundary for Android Debug Bridge (ADB) read-only device detection and server lifecycle.
/// </summary>
public interface IAdbService
{
    Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default);
    PlatformToolLocation LocateExecutable();
    Task<AdbVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default);
    Task<AdbOperationResult> StartServerAsync(CancellationToken cancellationToken = default);
    Task<AdbOperationResult> StopServerAsync(CancellationToken cancellationToken = default);
    Task<AdbOperationResult> EnumerateDevicesAsync(bool fetchProperties = true, CancellationToken cancellationToken = default);
}

/// <summary>
/// Prompts the user for explicit confirmation before executing disruptive operations (e.g. stopping ADB server).
/// </summary>
public interface IConfirmationService
{
    bool Confirm(string title, string message);
}

/// <summary>
/// Service boundary for read-only Fastboot bootloader detection and variable inspection.
/// </summary>
public interface IFastbootService
{
    Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default);
    PlatformToolLocation LocateExecutable();
    Task<FastbootVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default);
    Task<FastbootOperationResult> EnumerateDevicesAsync(bool fetchDetails = false, CancellationToken cancellationToken = default);
    Task<FastbootDeviceInfo?> ReadDeviceInfoAsync(string serial, CancellationToken cancellationToken = default);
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
