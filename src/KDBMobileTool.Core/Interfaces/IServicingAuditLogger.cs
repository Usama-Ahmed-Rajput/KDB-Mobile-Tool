using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Persistent sanitized audit log for servicing preflight evaluations.
/// </summary>
public interface IServicingAuditLogger
{
    string AuditFilePath { get; }
    IReadOnlyList<ServicingAuditEntry> GetRecentEntries(int maxCount = 50);
    Task RecordAsync(ServicingAuditEntry entry, CancellationToken cancellationToken = default);
}
