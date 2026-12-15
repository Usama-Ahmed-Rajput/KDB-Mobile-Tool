using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class DiagnosticsViewModel : ObservableObject, IDisposable
{
    private readonly IUnifiedDeviceMonitorService? _unifiedMonitor;
    private readonly IDiagnosticRuleEngine _ruleEngine;
    private readonly IDiagnosticHistoryService _historyService;
    private readonly IDispatcherService _dispatcher;
    private readonly IAppLogger _logger;
    private readonly Func<UnifiedDeviceInfo?, DiagnosticSessionSummary?, CancellationToken, Task>? _exportReportHandler;
    private CancellationTokenSource? _scanCts;
    private bool _disposed;

    [ObservableProperty]
    private UnifiedDeviceInfo? _selectedDevice;

    [ObservableProperty]
    private DiagnosticSessionSummary? _currentSession;

    [ObservableProperty]
    private DiagnosticRuleResult? _selectedFinding;

    [ObservableProperty]
    private string _overallHealthText = "No Scan Run";

    [ObservableProperty]
    private string _sessionSummaryText = "Select a connected device and click Run Diagnostics.";

    [ObservableProperty]
    private string _selectedSeverityFilter = "All";

    [ObservableProperty]
    private string _historySearchText = string.Empty;

    [ObservableProperty]
    private bool _isScanning;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private bool _hasFindings;

    [ObservableProperty]
    private bool _isEmpty = true;

    public DiagnosticsViewModel(
        IDiagnosticRuleEngine ruleEngine,
        IDiagnosticHistoryService historyService,
        IDispatcherService dispatcher,
        IAppLogger logger,
        IUnifiedDeviceMonitorService? unifiedMonitor = null,
        Func<UnifiedDeviceInfo?, DiagnosticSessionSummary?, CancellationToken, Task>? exportReportHandler = null)
    {
        _ruleEngine = ruleEngine ?? throw new ArgumentNullException(nameof(ruleEngine));
        _historyService = historyService ?? throw new ArgumentNullException(nameof(historyService));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _unifiedMonitor = unifiedMonitor;
        _exportReportHandler = exportReportHandler;

        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged += OnDevicesChanged;
            SyncConnectedDevices();
        }

        ReloadHistory();
    }

    public IReadOnlyList<string> SeverityFilters { get; } = ["All", "Critical", "Error", "Warning", "Information"];
    public ObservableCollection<UnifiedDeviceInfo> ConnectedDevices { get; } = [];
    public ObservableCollection<DiagnosticRuleResult> FilteredFindings { get; } = [];
    public ObservableCollection<string> Recommendations { get; } = [];
    public ObservableCollection<DiagnosticSessionSummary> HistorySessions { get; } = [];

    partial void OnSelectedSeverityFilterChanged(string value) => ApplySeverityFilter();

    partial void OnHistorySearchTextChanged(string value) => ReloadHistory();

    [RelayCommand]
    private async Task RunDiagnosticsAsync(CancellationToken cancellationToken)
    {
        if (IsScanning)
        {
            return;
        }

        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _scanCts.Token;

        IsScanning = true;
        HasError = false;
        ErrorMessage = null;

        try
        {
            var target = SelectedDevice ?? ConnectedDevices.FirstOrDefault();
            var session = await _ruleEngine.EvaluateAsync(target, token).ConfigureAwait(false);
            await _historyService.RecordSessionAsync(session, token).ConfigureAwait(false);

            _dispatcher.Invoke(() =>
            {
                ApplySession(session);
                ReloadHistory();
            });
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning("Diagnostics", "Diagnostic scan cancelled.");
            _dispatcher.Invoke(() => SessionSummaryText = "Diagnostic scan cancelled.");
        }
        catch (Exception ex)
        {
            _logger.LogError("Diagnostics", "Diagnostic scan failed.", ex);
            _dispatcher.Invoke(() =>
            {
                HasError = true;
                ErrorMessage = ex.Message;
            });
        }
        finally
        {
            _dispatcher.Invoke(() => IsScanning = false);
        }
    }

    [RelayCommand]
    private void CancelDiagnostics() => _scanCts?.Cancel();

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (_unifiedMonitor is not null)
        {
            await _unifiedMonitor.RefreshAsync(cancellationToken).ConfigureAwait(false);
        }

        await RunDiagnosticsAsync(cancellationToken).ConfigureAwait(false);
    }

    [RelayCommand]
    private Task ExportReportAsync(CancellationToken cancellationToken) =>
        _exportReportHandler is not null
            ? _exportReportHandler(SelectedDevice, CurrentSession, cancellationToken)
            : Task.CompletedTask;

    [RelayCommand]
    private async Task ClearHistoryAsync(CancellationToken cancellationToken)
    {
        await _historyService.ClearHistoryAsync(cancellationToken).ConfigureAwait(false);
        _dispatcher.Invoke(ReloadHistory);
    }

    private void OnDevicesChanged(object? sender, EventArgs e) =>
        _dispatcher.Invoke(SyncConnectedDevices);

    private void SyncConnectedDevices()
    {
        if (_unifiedMonitor is null)
        {
            return;
        }

        var previousId = SelectedDevice?.StableId;
        ConnectedDevices.Clear();
        foreach (var d in _unifiedMonitor.Devices)
        {
            ConnectedDevices.Add(d);
        }

        SelectedDevice = !string.IsNullOrWhiteSpace(previousId)
            ? ConnectedDevices.FirstOrDefault(d => d.StableId.Equals(previousId, StringComparison.OrdinalIgnoreCase))
              ?? ConnectedDevices.FirstOrDefault()
            : ConnectedDevices.FirstOrDefault();
    }

    private void ApplySession(DiagnosticSessionSummary session)
    {
        CurrentSession = session;
        OverallHealthText = session.OverallHealthDisplay;
        SessionSummaryText = session.SummaryText;

        Recommendations.Clear();
        foreach (var rec in session.Recommendations)
        {
            Recommendations.Add(rec);
        }

        ApplySeverityFilter();
    }

    private void ApplySeverityFilter()
    {
        FilteredFindings.Clear();
        if (CurrentSession is null)
        {
            HasFindings = false;
            IsEmpty = true;
            return;
        }

        IEnumerable<DiagnosticRuleResult> items = CurrentSession.Findings;
        if (!string.Equals(SelectedSeverityFilter, "All", StringComparison.OrdinalIgnoreCase) &&
            Enum.TryParse<DiagnosticRuleSeverity>(SelectedSeverityFilter, out var sev))
        {
            items = items.Where(f => f.Severity == sev);
        }

        foreach (var item in items)
        {
            FilteredFindings.Add(item);
        }

        SelectedFinding = FilteredFindings.FirstOrDefault();
        HasFindings = FilteredFindings.Count > 0;
        IsEmpty = !HasFindings;
    }

    private void ReloadHistory()
    {
        HistorySessions.Clear();
        foreach (var item in _historyService.GetHistory(searchFilter: HistorySearchText))
        {
            HistorySessions.Add(item);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_unifiedMonitor is not null)
        {
            _unifiedMonitor.DevicesChanged -= OnDevicesChanged;
        }

        _scanCts?.Cancel();
        _scanCts?.Dispose();
    }
}
