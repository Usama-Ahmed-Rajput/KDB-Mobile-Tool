using System.Text;
using System.Text.Json;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Services;

/// <summary>
/// Persistent JSON-backed settings service storing user preferences at
/// %LOCALAPPDATA%\KDBMobileTool\settings.json using atomic file writes.
/// </summary>
public sealed class JsonSettingsService : ISettingsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly IAppLogger _logger;
    private readonly object _syncLock = new();

    public JsonSettingsService(IAppLogger logger, string? settingsFilePath = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        SettingsFilePath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KDBMobileTool",
                "settings.json")
            : settingsFilePath;

        Current = CreateDefaults(logger.LogDirectory);
        Reload();
    }

    public AppSettings Current { get; private set; }
    public string SettingsFilePath { get; }

    public void Reload()
    {
        lock (_syncLock)
        {
            if (!File.Exists(SettingsFilePath))
            {
                _logger.LogInfo("Config", $"Settings file not found at '{SettingsFilePath}'. Using default settings.");
                return;
            }

            try
            {
                var json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
                var dto = JsonSerializer.Deserialize<PersistedSettingsDto>(json, SerializerOptions);
                if (dto is null)
                {
                    _logger.LogWarning("Config", "Settings file deserialized to null. Keeping safe defaults without overwriting.");
                    return;
                }

                Current.AutoRefreshOnUsbChange = dto.AutoRefreshOnUsbChange ?? true;
                Current.IncludeGenericUsbControllers = dto.IncludeGenericUsbControllers ?? false;
                Current.EnableDebugLogging = dto.EnableDebugLogging ?? true;
                Current.AdbExecutablePath = NormalizeOptionalPath(dto.AdbExecutablePath);
                Current.FastbootExecutablePath = NormalizeOptionalPath(dto.FastbootExecutablePath);

                _logger.LogInfo("Config", "Settings loaded successfully.");
            }
            catch (JsonException ex)
            {
                // Keep safe defaults in memory without overwriting the malformed file.
                _logger.LogWarning("Config", $"Malformed settings JSON ({ex.Message}). Using defaults without overwriting.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Never overwrite valid settings on a temporary read failure.
                _logger.LogError("Config", "Failed to read settings file. Preserving existing in-memory settings.", ex);
            }
        }
    }

    public bool TrySave(out string? errorMessage)
    {
        lock (_syncLock)
        {
            string? tempPath = null;
            try
            {
                var directory = Path.GetDirectoryName(SettingsFilePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var dto = new PersistedSettingsDto
                {
                    SchemaVersion = 1,
                    AutoRefreshOnUsbChange = Current.AutoRefreshOnUsbChange,
                    IncludeGenericUsbControllers = Current.IncludeGenericUsbControllers,
                    EnableDebugLogging = Current.EnableDebugLogging,
                    AdbExecutablePath = NormalizeOptionalPath(Current.AdbExecutablePath),
                    FastbootExecutablePath = NormalizeOptionalPath(Current.FastbootExecutablePath)
                };

                var json = JsonSerializer.Serialize(dto, SerializerOptions);
                tempPath = $"{SettingsFilePath}.{Guid.NewGuid():N}.tmp";

                using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(fs, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    fs.Flush(flushToDisk: true);
                }

                File.Move(tempPath, SettingsFilePath, overwrite: true);
                tempPath = null;

                _logger.LogInfo("Config", "Settings saved to disk.");
                errorMessage = null;
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = $"Unable to save settings: {ex.Message}";
                _logger.LogError("Config", "Failed to save settings.", ex);
                return false;
            }
            finally
            {
                if (tempPath is not null && File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch
                    {
                        // Ignore cleanup failure for temp file.
                    }
                }
            }
        }
    }

    private static AppSettings CreateDefaults(string logDirectory) =>
        new()
        {
            ProductName = "KDB MOBILE TOOL",
            BrandName = "KDB",
            OwnerName = "Usama Ahmed Rajput",
            Version = "1.0.2",
            ThemeName = "Dark Graphite",
            AccentName = "Deep Emerald Green (#1E6F50)",
            AutoRefreshOnUsbChange = true,
            IncludeGenericUsbControllers = false,
            EnableDebugLogging = true,
            LogDirectory = logDirectory
        };

    private static string? NormalizeOptionalPath(string? path) =>
        string.IsNullOrWhiteSpace(path) ? null : path.Trim();

    private sealed class PersistedSettingsDto
    {
        public int SchemaVersion { get; set; } = 1;
        public bool? AutoRefreshOnUsbChange { get; set; }
        public bool? IncludeGenericUsbControllers { get; set; }
        public bool? EnableDebugLogging { get; set; }
        public string? AdbExecutablePath { get; set; }
        public string? FastbootExecutablePath { get; set; }
    }
}
