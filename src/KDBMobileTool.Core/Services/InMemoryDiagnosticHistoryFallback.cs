using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// In-memory diagnostic history fallback used when no persistent history service is injected (e.g. unit tests).
/// </summary>
internal sealed class InMemoryDiagnosticHistoryFallback : IDiagnosticHistoryService
{
    private readonly List<DiagnosticSessionSummary> _sessions = [];

    public string HistoryFilePath => "InMemory";

    public IReadOnlyList<DiagnosticSessionSummary> GetHistory(string? deviceStableId = null, string? searchFilter = null) =>
        _sessions
            .Where(s => string.IsNullOrWhiteSpace(deviceStableId) || s.DeviceStableId.Equals(deviceStableId, StringComparison.OrdinalIgnoreCase))
            .Where(s => string.IsNullOrWhiteSpace(searchFilter) ||
                        s.DeviceDisplayName.Contains(searchFilter, StringComparison.OrdinalIgnoreCase) ||
                        s.SummaryText.Contains(searchFilter, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.Timestamp)
            .ToList();

    public Task RecordSessionAsync(DiagnosticSessionSummary session, CancellationToken cancellationToken = default)
    {
        _sessions.Insert(0, session);
        return Task.CompletedTask;
    }

    public Task ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        _sessions.Clear();
        return Task.CompletedTask;
    }
}
