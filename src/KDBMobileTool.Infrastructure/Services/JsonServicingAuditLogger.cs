using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Infrastructure.Services;

/// <summary>
/// Persists sanitized servicing preflight audit entries locally using atomic JSON writes.
/// </summary>
public sealed partial class JsonServicingAuditLogger : IServicingAuditLogger
{
    private const int MaxStoredEntries = 200;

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
    private List<ServicingAuditEntry> _cache;

    public JsonServicingAuditLogger(IAppLogger logger, string? auditFilePath = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        AuditFilePath = string.IsNullOrWhiteSpace(auditFilePath)
            ? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "KDBMobileTool",
                "servicing-audit.json")
            : auditFilePath;

        _cache = LoadSafe();
    }

    public string AuditFilePath { get; }

    public IReadOnlyList<ServicingAuditEntry> GetRecentEntries(int maxCount = 50)
    {
        _ioLock.Wait();
        try
        {
            return _cache.Take(Math.Max(1, maxCount)).ToList();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task RecordAsync(ServicingAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        cancellationToken.ThrowIfCancellationRequested();

        var sanitized = entry with
        {
            OperationName = Sanitize(entry.OperationName),
            DeviceSummary = Sanitize(entry.DeviceSummary),
            Summary = Sanitize(entry.Summary)
        };

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache.Insert(0, sanitized);
            if (_cache.Count > MaxStoredEntries)
            {
                _cache = _cache.Take(MaxStoredEntries).ToList();
            }

            await WriteAtomicAsync(_cache, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private List<ServicingAuditEntry> LoadSafe()
    {
        if (!File.Exists(AuditFilePath))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(AuditFilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            return JsonSerializer.Deserialize<List<ServicingAuditEntry>>(json, JsonOptions) ?? [];
        }
        catch (JsonException ex)
        {
            _logger.LogWarning("Preflight", $"Servicing audit JSON is corrupt; starting with empty audit cache: {ex.Message}");
            return [];
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Preflight", $"Unable to read servicing audit file: {ex.Message}");
            return [];
        }
    }

    private async Task WriteAtomicAsync(List<ServicingAuditEntry> entries, CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(AuditFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = $"{AuditFilePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var json = JsonSerializer.Serialize(entries, JsonOptions);
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
            File.Move(tempPath, AuditFilePath, overwrite: true);
        }
        catch (OperationCanceledException)
        {
            TryDeleteTemp(tempPath);
            throw;
        }
        catch (Exception ex)
        {
            TryDeleteTemp(tempPath);
            _logger.LogError("Preflight", "Failed to persist servicing audit entry.", ex);
        }
    }

    private static void TryDeleteTemp(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath)) File.Delete(tempPath);
        }
        catch
        {
            // Ignore cleanup failure.
        }
    }

    private static string Sanitize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : SensitivePatternRegex().Replace(value, "$1=[REDACTED]");
}
