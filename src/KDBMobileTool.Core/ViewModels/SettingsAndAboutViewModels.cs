using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IDeviceManagerService _deviceManager;
    private readonly IAppLogger _logger;
    private readonly IFilePickerService? _filePicker;

    [ObservableProperty]
    private bool _autoRefreshOnUsbChange;

    [ObservableProperty]
    private bool _includeGenericUsbControllers;

    [ObservableProperty]
    private bool _enableDebugLogging;

    [ObservableProperty]
    private string _adbExecutablePath = string.Empty;

    [ObservableProperty]
    private string _fastbootExecutablePath = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Settings are stored locally in JSON.";

    [ObservableProperty]
    private bool _hasValidationError;

    public SettingsViewModel(
        ISettingsService settingsService,
        IDeviceManagerService deviceManager,
        IAppLogger logger,
        IFilePickerService? filePicker = null)
    {
        _settingsService = settingsService;
        _deviceManager = deviceManager;
        _logger = logger;
        _filePicker = filePicker;

        _autoRefreshOnUsbChange = settingsService.Current.AutoRefreshOnUsbChange;
        _includeGenericUsbControllers = settingsService.Current.IncludeGenericUsbControllers;
        _enableDebugLogging = settingsService.Current.EnableDebugLogging;
        _adbExecutablePath = settingsService.Current.AdbExecutablePath ?? string.Empty;
        _fastbootExecutablePath = settingsService.Current.FastbootExecutablePath ?? string.Empty;
    }

    public string ProductName => _settingsService.Current.ProductName;
    public string OwnerName => _settingsService.Current.OwnerName;
    public string ThemeName => _settingsService.Current.ThemeName;
    public string AccentName => _settingsService.Current.AccentName;
    public string ApplicationVersion => _settingsService.Current.Version;
    public string LogDirectory => _settingsService.Current.LogDirectory;
    public string SettingsFilePath => _settingsService.SettingsFilePath;

    partial void OnAutoRefreshOnUsbChangeChanged(bool value)
    {
        _settingsService.Current.AutoRefreshOnUsbChange = value;
        _logger.LogInfo("Settings", $"Auto-refresh on USB change set to {value}.");
        SaveToggleState();
    }

    partial void OnIncludeGenericUsbControllersChanged(bool value)
    {
        _settingsService.Current.IncludeGenericUsbControllers = value;
        _logger.LogInfo("Settings", $"Include generic USB hubs/controllers set to {value}.");
        SaveToggleState();
        _ = RefreshDevicesSafelyAsync();
    }

    partial void OnEnableDebugLoggingChanged(bool value)
    {
        _settingsService.Current.EnableDebugLogging = value;
        _logger.LogInfo("Settings", $"Debug logging preference set to {value}.");
        SaveToggleState();
    }

    [RelayCommand]
    private void BrowseAdbPath()
    {
        var picked = _filePicker?.PickExecutableFile("Select adb.exe", "adb.exe");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            AdbExecutablePath = picked;
            HasValidationError = false;
            StatusMessage = "ADB path selected. Click Save Settings to persist.";
        }
    }

    [RelayCommand]
    private void ClearAdbPath()
    {
        AdbExecutablePath = string.Empty;
        HasValidationError = false;
        StatusMessage = "ADB path cleared. Click Save Settings to persist.";
    }

    [RelayCommand]
    private void BrowseFastbootPath()
    {
        var picked = _filePicker?.PickExecutableFile("Select fastboot.exe", "fastboot.exe");
        if (!string.IsNullOrWhiteSpace(picked))
        {
            FastbootExecutablePath = picked;
            HasValidationError = false;
            StatusMessage = "Fastboot path selected. Click Save Settings to persist.";
        }
    }

    [RelayCommand]
    private void ClearFastbootPath()
    {
        FastbootExecutablePath = string.Empty;
        HasValidationError = false;
        StatusMessage = "Fastboot path cleared. Click Save Settings to persist.";
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (!ValidateExecutablePath(AdbExecutablePath, "adb.exe", out var adbError))
        {
            HasValidationError = true;
            StatusMessage = adbError!;
            return;
        }

        if (!ValidateExecutablePath(FastbootExecutablePath, "fastboot.exe", out var fastbootError))
        {
            HasValidationError = true;
            StatusMessage = fastbootError!;
            return;
        }

        _settingsService.Current.AdbExecutablePath = string.IsNullOrWhiteSpace(AdbExecutablePath)
            ? null
            : AdbExecutablePath.Trim();
        _settingsService.Current.FastbootExecutablePath = string.IsNullOrWhiteSpace(FastbootExecutablePath)
            ? null
            : FastbootExecutablePath.Trim();
        _settingsService.Current.AutoRefreshOnUsbChange = AutoRefreshOnUsbChange;
        _settingsService.Current.IncludeGenericUsbControllers = IncludeGenericUsbControllers;
        _settingsService.Current.EnableDebugLogging = EnableDebugLogging;

        if (_settingsService.TrySave(out var saveError))
        {
            HasValidationError = false;
            StatusMessage = "Settings validated and saved.";
            _logger.LogInfo("Settings", "User settings saved successfully.");
        }
        else
        {
            HasValidationError = true;
            StatusMessage = saveError ?? "Failed to save settings.";
        }
    }

    public static bool ValidateExecutablePath(string? path, string expectedFileName, out string? errorMessage)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            errorMessage = null;
            return true;
        }

        var trimmed = path.Trim();
        if (!trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = $"Invalid path: '{Path.GetFileName(trimmed)}' must be a .exe executable.";
            return false;
        }

        if (!File.Exists(trimmed))
        {
            errorMessage = $"Executable not found: '{trimmed}'.";
            return false;
        }

        var actualName = Path.GetFileName(trimmed);
        if (!actualName.Equals(expectedFileName, StringComparison.OrdinalIgnoreCase))
        {
            errorMessage = $"Expected '{expectedFileName}', but selected '{actualName}'.";
            return false;
        }

        errorMessage = null;
        return true;
    }

    private void SaveToggleState()
    {
        if (!_settingsService.TrySave(out var error))
        {
            HasValidationError = true;
            StatusMessage = error ?? "Failed to persist settings.";
        }
    }

    private async Task RefreshDevicesSafelyAsync()
    {
        try
        {
            await _deviceManager.RefreshAsync().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation during settings change.
        }
        catch (Exception ex)
        {
            _logger.LogError("Settings", "Failed to refresh USB devices after settings change.", ex);
        }
    }
}

public sealed class AboutViewModel
{
    public AboutViewModel(ISettingsService settingsService)
    {
        ProductName = settingsService.Current.ProductName;
        BrandName = settingsService.Current.BrandName;
        OwnerName = settingsService.Current.OwnerName;
        Version = settingsService.Current.Version;
    }

    public string ProductName { get; }
    public string BrandName { get; }
    public string OwnerName { get; }
    public string Version { get; }
    public string Description =>
        "Commercial-grade Windows desktop servicing foundation for mobile technicians. " +
        "Phase 2.1 adds persistent JSON configuration and a safe asynchronous process runner foundation " +
        "for upcoming ADB and Fastboot protocol modules.";
    public string PhaseScope => "Phase 2.1 — Configuration Persistence & Process Runner Foundation";
}
