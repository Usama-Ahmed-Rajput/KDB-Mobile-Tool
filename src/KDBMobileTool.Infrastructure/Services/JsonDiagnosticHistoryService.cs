using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Services;

/// <summary>
/// Persists sanitized diagnostic session summaries locally using atomic JSON writes.
/// Recovers safely from corrupt files without crashing or overwriting valid history on temporary I/O errors.
/// </summary>
public sealed partial class JsonDiagnosticHistoryService : IDiagnosticHistoryService
{
    private const int MaxStoredSessions = 200;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    [GeneratedRegex(@"(?i)(password|passwd|token|secret|private[_\s-]?key|api[_\s-]?key|auth[_\s-]?header)\s*[:=]\s*\S+", RegexOptions.CultureInvariant)]
    private static partial Regex SensitivePatternRegex();

    private readonly IAppLogger _logger;
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private List<DiagnosticSessionSummary> _cache;

    public JsonDiagnosticHistoryService(IAppLogger logger, string? historyFilePath = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        HistoryFilePath = string.IsNullOrWhiteSpace(historyFilePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KDBMobileTool",
                "diagnostic-history.json")
            : historyFilePath;

        _cache = LoadFromDiskSafe();
    }

    public string HistoryFilePath { get; }

    public IReadOnlyList<DiagnosticSessionSummary> GetHistory(
        string? deviceStableId = null,
        string? searchFilter = null)
    {
        _ioLock.Wait();
        try
        {
            IEnumerable<DiagnosticSessionSummary> query = _cache;

            if (!string.IsNullOrWhiteSpace(deviceStableId))
            {
                query = query.Where(s => s.DeviceStableId.Equals(deviceStableId, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(searchFilter))
            {
                var term = searchFilter.Trim();
                query = query.Where(s =>
                    s.DeviceDisplayName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.Manufacturer.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.SummaryText.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    s.ConnectionMode.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            return query
                .OrderByDescending(s => s.Timestamp)
                .ToList();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task RecordSessionAsync(
        DiagnosticSessionSummary session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        var sanitized = SanitizeSession(session);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache.Insert(0, sanitized);
            if (_cache.Count > MaxStoredSessions)
            {
                _cache = _cache.Take(MaxStoredSessions).ToList();
            }

            await WriteAtomicAsync(_cache, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task ClearHistoryAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache.Clear();
            await WriteAtomicAsync(_cache, cancellationToken).ConfigureAwait(false);
            _logger.LogInfo("Diagnostics", "Cleared diagnostic session history.");
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private List<DiagnosticSessionSummary> LoadFromDiskSafe()
    {
        if (!File.Exists(HistoryFilePath))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(HistoryFilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            var parsed = JsonSerializer.Deserialize<List<DiagnosticSessionSummary>>(json, JsonOptions);
            return parsed ?? [];
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("Diagnostics", $"Diagnostic history JSON is corrupt; starting with empty session cache: {ex.Message}");
            return [];
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Diagnostics", $"Unable to read diagnostic history file: {ex.Message}");
            return [];
        }
    }

    private async Task WriteAtomicAsync(List<DiagnosticSessionSummary> sessions, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(HistoryFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{HistoryFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var json = JsonSerializer.Serialize(sessions, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, HistoryFilePath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            TryDeleteTemp(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDeleteTemp(tempPath);
            _logger.LogError("Diagnostics", "Failed to persist diagnostic history.", ex);
        }
    }

    private static void TryDeleteTemp(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private static DiagnosticSessionSummary SanitizeSession(DiagnosticSessionSummary session) =>
        session with
        {
            DeviceDisplayName = Sanitize(session.DeviceDisplayName),
            Manufacturer = Sanitize(session.Manufacturer),
            SummaryText = Sanitize(session.SummaryText),
            Findings = session.Findings.Select(f => f with
            {
                Description = Sanitize(f.Description),
                Evidence = Sanitize(f.Evidence),
                RecommendedAction = Sanitize(f.RecommendedAction)
            }).ToList(),
            Recommendations = session.Recommendations.Select(Sanitize).ToList()
        };

    private static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return SensitivePatternRegex().Replace(value, "$1=[REDACTED]");
    }
}
