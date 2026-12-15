using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Persistent local store for sanitized diagnostic session history.
/// </summary>
public interface IDiagnosticHistoryService
{
    string HistoryFilePath { get; }

    IReadOnlyList<DiagnosticSessionSummary> GetHistory(
        string? deviceStableId = null,
        string? searchFilter = null);

    Task RecordSessionAsync(
        DiagnosticSessionSummary session,
        CancellationToken cancellationToken = default);

    Task ClearHistoryAsync(CancellationToken cancellationToken = default);
}
