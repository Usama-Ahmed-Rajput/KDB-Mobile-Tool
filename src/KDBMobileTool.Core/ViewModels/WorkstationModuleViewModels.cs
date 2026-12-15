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
    string? PickSaveReportFile(string defaultFileName);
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
    public string ProtocolBoundary => "ADB & Fastboot active (Phase 2.2/2.3) + Driver Inspection (Phase 2.5)";
}
