using CommunityToolkit.Mvvm.ComponentModel;
using KDBMobileTool.Core.Interfaces;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly IDeviceManagerService _deviceManager;
    private readonly IAppLogger _logger;

    [ObservableProperty]
    private bool _autoRefreshOnUsbChange;

    [ObservableProperty]
    private bool _includeGenericUsbControllers;

    public SettingsViewModel(
        ISettingsService settingsService,
        IDeviceManagerService deviceManager,
        IAppLogger logger)
    {
        _settingsService = settingsService;
        _deviceManager = deviceManager;
        _logger = logger;

        _autoRefreshOnUsbChange = settingsService.Current.AutoRefreshOnUsbChange;
        _includeGenericUsbControllers = settingsService.Current.IncludeGenericUsbControllers;
    }

    public string ProductName => _settingsService.Current.ProductName;
    public string OwnerName => _settingsService.Current.OwnerName;
    public string ThemeName => _settingsService.Current.ThemeName;
    public string AccentName => _settingsService.Current.AccentName;
    public string ApplicationVersion => _settingsService.Current.Version;
    public string LogDirectory => _settingsService.Current.LogDirectory;

    partial void OnAutoRefreshOnUsbChangeChanged(bool value)
    {
        _settingsService.Current.AutoRefreshOnUsbChange = value;
        _logger.LogInfo("Settings", $"Auto-refresh on USB change set to {value}.");
    }

    partial void OnIncludeGenericUsbControllersChanged(bool value)
    {
        _settingsService.Current.IncludeGenericUsbControllers = value;
        _logger.LogInfo("Settings", $"Include generic USB hubs/controllers set to {value}.");
        _ = RefreshDevicesSafelyAsync();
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
        "Phase 1 provides real-time Windows USB device enumeration, structured diagnostics logging, " +
        "and clean service boundaries for upcoming ADB and Fastboot protocol modules.";
    public string PhaseScope => "Phase 1 — Windows Desktop Foundation & USB Device Detection";
}
