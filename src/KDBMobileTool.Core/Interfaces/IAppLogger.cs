using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Structured application logger interface. Implementations must never log passwords, tokens, or secrets.
/// </summary>
public interface IAppLogger
{
    string LogDirectory { get; }
    string CurrentLogFilePath { get; }

    event EventHandler<LogEntry>? EntryLogged;

    void LogDebug(string category, string message);
    void LogInfo(string category, string message);
    void LogWarning(string category, string message);
    void LogError(string category, string message, Exception? exception = null);

    IReadOnlyList<LogEntry> GetRecentEntries(int maxCount = 250);
    void ClearInMemoryEntries();
}
