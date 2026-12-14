using System.Reflection;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Services;

/// <summary>
/// Phase 1 preparation boundary for ADB. Does not execute shell commands or hardcode paths.
/// </summary>
public sealed class StubAdbService : IAdbService
{
    public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var status = new ProtocolStatusInfo(
            ProtocolName: "ADB",
            State: "Standby (Phase 2)",
            Detail: "Service boundary initialized. ADB transport will be integrated in Phase 2.",
            IsConfigured: false);

        return Task.FromResult(status);
    }
}

/// <summary>
/// Phase 1 preparation boundary for Fastboot. Does not execute shell commands or hardcode paths.
/// </summary>
public sealed class StubFastbootService : IFastbootService
{
    public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var status = new ProtocolStatusInfo(
            ProtocolName: "Fastboot",
            State: "Standby (Phase 2)",
            Detail: "Service boundary initialized. Fastboot transport will be integrated in Phase 2.",
            IsConfigured: false);

        return Task.FromResult(status);
    }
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
