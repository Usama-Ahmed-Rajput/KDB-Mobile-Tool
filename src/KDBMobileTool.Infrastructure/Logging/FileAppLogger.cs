using System.Text;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Logging;

/// <summary>
/// Thread-safe structured file and in-memory logger.
/// </summary>
public sealed class FileAppLogger : IAppLogger
{
    private const int MaxInMemoryEntries = 1000;
    private readonly object _syncLock = new();
    private readonly List<LogEntry> _entries = [];

    public FileAppLogger(string? logDirectory = null)
    {
        LogDirectory = string.IsNullOrWhiteSpace(logDirectory)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KDBMobileTool",
                "Logs")
            : logDirectory;

        Directory.CreateDirectory(LogDirectory);
        CurrentLogFilePath = Path.Combine(
            LogDirectory,
            $"kdb-mobile-tool-{DateTime.Now:yyyy-MM-dd}.log");
    }

    public string LogDirectory { get; }
    public string CurrentLogFilePath { get; }

    public event EventHandler<LogEntry>? EntryLogged;

    public void LogDebug(string category, string message) =>
        WriteEntry(LogLevel.Debug, category, message);

    public void LogInfo(string category, string message) =>
        WriteEntry(LogLevel.Info, category, message);

    public void LogWarning(string category, string message) =>
        WriteEntry(LogLevel.Warning, category, message);

    public void LogError(string category, string message, Exception? exception = null)
    {
        var summary = exception is null
            ? null
            : $"{exception.GetType().Name}: {exception.Message}";
        WriteEntry(LogLevel.Error, category, message, summary);
    }

    public IReadOnlyList<LogEntry> GetRecentEntries(int maxCount = 250)
    {
        lock (_syncLock)
        {
            if (maxCount <= 0 || _entries.Count == 0)
            {
                return Array.Empty<LogEntry>();
            }

            return _entries
                .TakeLast(maxCount)
                .Reverse()
                .ToList();
        }
    }

    public void ClearInMemoryEntries()
    {
        lock (_syncLock)
        {
            _entries.Clear();
        }
    }

    private void WriteEntry(LogLevel level, string category, string message, string? exceptionSummary = null)
    {
        var entry = new LogEntry(
            DateTimeOffset.Now,
            level,
            string.IsNullOrWhiteSpace(category) ? "General" : category.Trim(),
            message,
            exceptionSummary);

        lock (_syncLock)
        {
            _entries.Add(entry);
            if (_entries.Count > MaxInMemoryEntries)
            {
                _entries.RemoveAt(0);
            }

            TryAppendToFile(entry);
        }

        EntryLogged?.Invoke(this, entry);
    }

    private void TryAppendToFile(LogEntry entry)
    {
        try
        {
            var sb = new StringBuilder()
                .Append('[')
                .Append(entry.TimestampDisplay)
                .Append("] [")
                .Append(entry.Level.ToString().ToUpperInvariant())
                .Append("] [")
                .Append(entry.Category)
                .Append("] ")
                .Append(entry.Message);

            if (!string.IsNullOrWhiteSpace(entry.ExceptionSummary))
            {
                sb.Append(" | ").Append(entry.ExceptionSummary);
            }

            sb.AppendLine();
            File.AppendAllText(CurrentLogFilePath, sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            // Logging must never crash the application if disk I/O is temporarily unavailable.
        }
    }
}
