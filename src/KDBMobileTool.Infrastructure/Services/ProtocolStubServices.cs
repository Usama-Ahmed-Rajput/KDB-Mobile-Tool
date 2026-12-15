using System.Reflection;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Services;

/// <summary>
/// Phase 1/2.2 preparation boundary for Fastboot (Phase 2.3+).
/// Does not execute shell commands or hardcode paths.
/// </summary>
public sealed class StubFastbootService : IFastbootService
{
    public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var status = new ProtocolStatusInfo(
            ProtocolName: "Fastboot",
            State: "Standby (Phase 2)",
            Detail: "Service boundary initialized.",
            IsConfigured: false);

        return Task.FromResult(status);
    }

    public PlatformToolLocation LocateExecutable() => new(false, null, "Stub");

    public Task<FastbootVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new FastbootVersionInfo(false, null, "Stub", "Unavailable", "Stub"));

    public Task<FastbootOperationResult> EnumerateDevicesAsync(bool fetchDetails = false, CancellationToken cancellationToken = default) =>
        Task.FromResult(new FastbootOperationResult(false, "Stub", Array.Empty<FastbootDeviceInfo>()));

    public Task<FastbootDeviceInfo?> ReadDeviceInfoAsync(string serial, CancellationToken cancellationToken = default) =>
        Task.FromResult<FastbootDeviceInfo?>(null);
}

/// <summary>
/// Provides Phase 1 application settings and runtime metadata.
/// </summary>
public sealed class AppSettingsService : ISettingsService
{
    public AppSettingsService(IAppLogger logger)
    {
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3)
            ?? "1.0.0";

        Current = new AppSettings
        {
            ProductName = "KDB MOBILE TOOL",
            BrandName = "KDB",
            OwnerName = "Usama Ahmed Rajput",
            Version = "1.0.2",
            ThemeName = "Dark Graphite",
            AccentName = "Deep Emerald Green (#1E6F50)",
            AutoRefreshOnUsbChange = true,
            IncludeGenericUsbControllers = false,
            LogDirectory = logger.LogDirectory
        };
    }

    public AppSettings Current { get; }
    public string SettingsFilePath => string.Empty;
    public bool TrySave(out string? errorMessage)
    {
        errorMessage = null;
        return true;
    }
    public void Reload() { }
}
