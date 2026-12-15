using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DriversViewModel : ObservableObject
{
    private readonly IDriverInspectionService? _inspectionService;
    private readonly IDispatcherService _dispatcher;
    private readonly IClipboardService? _clipboard;
    private readonly IFilePickerService? _filePicker;
    private readonly IAppLogger? _logger;
    private DriverInspectionResult? _lastResult;

    [ObservableProperty]
    private int _totalDevices;

    [ObservableProperty]
    private int _healthyCount;

    [ObservableProperty]
    private int _missingCount;

    [ObservableProperty]
    private int _problematicCount;

    [ObservableProperty]
    private bool _includeAllUsb;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _hasDrivers;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _statusMessage = "Click 'Scan Drivers' to inspect Windows USB driver health.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyHardwareIdCommand))]
    private DriverInfo? _selectedDriver;

    [ObservableProperty]
    private bool _hasGuidance;

    public DriversViewModel(
        IDriverInspectionService? inspectionService,
        IDispatcherService dispatcher,
        IClipboardService? clipboard = null,
        IFilePickerService? filePicker = null,
        IAppLogger? logger = null)
    {
        _inspectionService = inspectionService;
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _clipboard = clipboard;
        _filePicker = filePicker;
        _logger = logger;
    }

    public ObservableCollection<DriverInfo> Drivers { get; } = [];

    partial void OnSelectedDriverChanged(DriverInfo? value) =>
        HasGuidance = value?.Guidance is not null;

    partial void OnIncludeAllUsbChanged(bool value) =>
        _ = ScanDriversAsync(CancellationToken.None);

    [RelayCommand]
    private async Task ScanDriversAsync(CancellationToken cancellationToken)
    {
        if (_inspectionService is null)
        {
            StatusMessage = "Driver inspection service is not configured.";
            return;
        }

        IsScanning = true;
        HasError = false;
        StatusMessage = "Inspecting Windows USB drivers...";

        try
        {
            var result = await _inspectionService.InspectDriversAsync(IncludeAllUsb, cancellationToken)
                .ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                _lastResult = result;
                var prevId = SelectedDriver?.DeviceId;
                Drivers.Clear();
                foreach (var d in result.Drivers)
                {
                    Drivers.Add(d);
                }

                SelectedDriver = !string.IsNullOrWhiteSpace(prevId)
                    ? Drivers.FirstOrDefault(d => d.DeviceId.Equals(prevId, StringComparison.OrdinalIgnoreCase))
                      ?? Drivers.FirstOrDefault()
                    : Drivers.FirstOrDefault();

                TotalDevices = result.TotalDevices;
                HealthyCount = result.HealthyCount;
                MissingCount = result.MissingCount;
                ProblematicCount = result.ProblematicCount;
                HasDrivers = Drivers.Count > 0;
                HasError = !result.Success;
                StatusMessage = result.Message;
                ExportReportCommand.NotifyCanExecuteChanged();
            });
        }
        catch (OperationCanceledException)
        {
            _dispatcher.Invoke(() => StatusMessage = "Driver scan cancelled.");
        }
        finally
        {
            _dispatcher.Invoke(() => IsScanning = false);
        }
    }

    [RelayCommand]
    private Task RefreshAsync(CancellationToken cancellationToken) =>
        ScanDriversAsync(cancellationToken);

    private bool CanCopyHardwareId() =>
        SelectedDriver is not null && !string.IsNullOrWhiteSpace(SelectedDriver.HardwareId);

    [RelayCommand(CanExecute = nameof(CanCopyHardwareId))]
    private void CopyHardwareId()
    {
        if (SelectedDriver is null)
        {
            return;
        }

        _clipboard?.SetText(SelectedDriver.HardwareId);
        StatusMessage = $"Copied Hardware ID: {SelectedDriver.HardwareId}";
    }

    private bool CanExportReport() => _lastResult is not null && _inspectionService is not null;

    [RelayCommand(CanExecute = nameof(CanExportReport))]
    private void ExportReport()
    {
        if (_lastResult is null || _inspectionService is null || _filePicker is null)
        {
            return;
        }

        var path = _filePicker.PickSaveReportFile($"kdb-driver-report-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            var report = _inspectionService.BuildDiagnosticReport(_lastResult);
            File.WriteAllText(path, report);
            StatusMessage = $"Diagnostic report exported to {Path.GetFileName(path)}.";
            _logger?.LogInfo("Drivers", $"Exported driver diagnostic report to '{path}'.");
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = $"Failed to export report: {ex.Message}";
            _logger?.LogError("Drivers", "Failed to export driver diagnostic report.", ex);
        }
    }
}
