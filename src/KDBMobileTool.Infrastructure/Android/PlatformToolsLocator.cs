using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Android;

/// <summary>
/// Discovers adb.exe and fastboot.exe in strict priority order:
/// 1. User-configured path from persistent settings
/// 2. Application Tools\platform-tools\
/// 3. Windows PATH
/// 4. %LOCALAPPDATA%\Android\Sdk\platform-tools\
/// </summary>
public sealed class PlatformToolsLocator : IPlatformToolsLocator
{
    private readonly ISettingsService _settingsService;
    private readonly Func<string, bool> _fileExists;
    private readonly string _appBaseDirectory;
    private readonly string? _pathEnv;
    private readonly string? _localAppData;

    public PlatformToolsLocator(
        ISettingsService settingsService,
        Func<string, bool>? fileExists = null,
        string? appBaseDirectory = null,
        string? pathEnv = null,
        string? localAppData = null)
    {
        _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));
        _fileExists = fileExists ?? File.Exists;
        _appBaseDirectory = appBaseDirectory ?? AppContext.BaseDirectory;
        _pathEnv = pathEnv ?? Environment.GetEnvironmentVariable("PATH");
        _localAppData = localAppData ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }

    public PlatformToolLocation LocateAdb() =>
        LocateTool("adb.exe", _settingsService.Current.AdbExecutablePath);

    public PlatformToolLocation LocateFastboot() =>
        LocateTool("fastboot.exe", _settingsService.Current.FastbootExecutablePath);

    private PlatformToolLocation LocateTool(string executableName, string? configuredPath)
    {
        // 1. User-configured path from persistent settings
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var trimmed = configuredPath.Trim();
            if (_fileExists(trimmed))
            {
                return new PlatformToolLocation(true, trimmed, "Configured in Settings");
            }
        }

        // 2. Application Tools/platform-tools/<exe>
        if (!string.IsNullOrWhiteSpace(_appBaseDirectory))
        {
            var bundledPath = Path.Combine(_appBaseDirectory, "Tools", "platform-tools", executableName);
            if (_fileExists(bundledPath))
            {
                return new PlatformToolLocation(true, bundledPath, "Application Tools\\platform-tools");
            }
        }

        // 3. Windows PATH
        if (!string.IsNullOrWhiteSpace(_pathEnv))
        {
            var entries = _pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var dir in entries)
            {
                try
                {
                    var candidate = Path.Combine(dir, executableName);
                    if (_fileExists(candidate))
                    {
                        return new PlatformToolLocation(true, candidate, "Windows PATH");
                    }
                }
                catch
                {
                    // Ignore malformed PATH entries.
                }
            }
        }

        // 4. %LOCALAPPDATA%\Android\Sdk\platform-tools\<exe>
        if (!string.IsNullOrWhiteSpace(_localAppData))
        {
            var sdkPath = Path.Combine(_localAppData, "Android", "Sdk", "platform-tools", executableName);
            if (_fileExists(sdkPath))
            {
                return new PlatformToolLocation(true, sdkPath, "Android SDK (LocalAppData)");
            }
        }

        return new PlatformToolLocation(
            false,
            null,
            $"{executableName} not found. Configure path in Settings or install Android Platform-Tools.");
    }
}
