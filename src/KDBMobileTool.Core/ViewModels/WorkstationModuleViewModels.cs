using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

/// <summary>
/// Abstracts file selection for firmware/package preparation UI without coupling Core to Win32 dialogs.
/// </summary>
public interface IFilePickerService
{
    string? PickFirmwareFile();
    string? PickExecutableFile(string title, string expectedFileName);
}

public sealed partial class BrandWorkspaceViewModel : ObservableObject
{
    private readonly IFilePickerService? _filePicker;
    private readonly IAppLogger _logger;

    [ObservableProperty]
    private BrandProfile _selectedBrand = BrandCatalog.All[0];

    [ObservableProperty]
    private string _selectedFirmwarePath = "No firmware package selected";

    [ObservableProperty]
    private bool _hasFirmwareSelected;

    public BrandWorkspaceViewModel(IAppLogger logger, IFilePickerService? filePicker = null)
    {
        _logger = logger;
        _filePicker = filePicker;
    }

    public bool IsServicingEnabled => false;
    public string FuturePhaseNotice => "Coming in a future phase — servicing operations are disabled in Phase 1.2.";

    [RelayCommand]
    private void SelectFirmwareFile()
    {
        if (_filePicker is null)
        {
            return;
        }

        var path = _filePicker.PickFirmwareFile();
        if (!string.IsNullOrWhiteSpace(path))
        {
            SelectedFirmwarePath = path;
            HasFirmwareSelected = true;
            _logger.LogInfo("Workspace", $"Selected firmware path for preparation ({SelectedBrand.DisplayName}): {Path.GetFileName(path)}");
        }
    }

    [RelayCommand]
    private void ClearFirmwareFile()
    {
        SelectedFirmwarePath = "No firmware package selected";
        HasFirmwareSelected = false;
    }
}

public sealed partial class ProtocolWorkspaceViewModel : ObservableObject
{
    [ObservableProperty]
    private ProtocolStatusInfo _statusInfo;

    public ProtocolWorkspaceViewModel(string protocolName, string description)
    {
        ProtocolName = protocolName;
        Description = description;
        _statusInfo = new ProtocolStatusInfo(
            protocolName,
            "Coming in a future phase",
            "Transport integration is scheduled for Phase 2+. No commands are executed in Phase 1.2.",
            false);
    }

    public string ProtocolName { get; }
    public string Description { get; }
    public bool IsProtocolEnabled => false;
}

public sealed class ConfigurationViewModel
{
    public ConfigurationViewModel(ISettingsService settingsService)
    {
        ProductName = settingsService.Current.ProductName;
        Version = settingsService.Current.Version;
        OwnerName = settingsService.Current.OwnerName;
        LogDirectory = settingsService.Current.LogDirectory;
    }

    public string ProductName { get; }
    public string Version { get; }
    public string OwnerName { get; }
    public string LogDirectory { get; }
    public string ClassificationMode => "Strict Mobile Servicing Classifier (Phase 1.2)";
    public string WmiFilter => "Win32_PnPEntity (PNPDeviceID LIKE 'USB%')";
    public string ProtocolBoundary => "ADB & Fastboot standby interfaces (Phase 2+)";
}

public sealed partial class DriversViewModel : ObservableObject, IDisposable
{
    private readonly IDeviceManagerService _deviceManager;
    private readonly IDispatcherService _dispatcher;
    private bool _disposed;

    public DriversViewModel(IDeviceManagerService deviceManager, IDispatcherService dispatcher)
    {
        _deviceManager = deviceManager;
        _dispatcher = dispatcher;
        _deviceManager.DevicesChanged += OnDevicesChanged;
        Sync();
    }

    public ObservableCollection<UsbDeviceInfo> MobileDrivers { get; } = [];

    [ObservableProperty]
    private bool _hasMobileDrivers;

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) =>
        _deviceManager.RefreshAsync(cancellationToken);

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(Sync);

    private void Sync()
    {
        MobileDrivers.Clear();
        foreach (var d in _deviceManager.ConnectedDevices)
        {
            MobileDrivers.Add(d);
        }

        HasMobileDrivers = MobileDrivers.Count > 0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _deviceManager.DevicesChanged -= OnDevicesChanged;
    }
}
