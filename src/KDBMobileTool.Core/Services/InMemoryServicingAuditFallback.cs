using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// In-memory audit logger fallback used when no persistent audit logger is injected (e.g. unit tests).
/// </summary>
internal sealed class InMemoryServicingAuditFallback : IServicingAuditLogger
{
    private readonly List<ServicingAuditEntry> _entries = [];

    public string AuditFilePath => "InMemory";

    public IReadOnlyList<ServicingAuditEntry> GetRecentEntries(int maxCount = 50) =>
        _entries.Take(maxCount).ToList();

    public Task RecordAsync(ServicingAuditEntry entry, CancellationToken cancellationToken = default)
    {
        _entries.Insert(0, entry);
        return Task.CompletedTask;
    }
}
