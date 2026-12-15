using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Infrastructure.Android;

/// <summary>
/// Real Fastboot service executing strictly allowlisted read-only commands via <see cref="IProcessRunner"/>.
/// Never executes flashing, erasing, unlocking, or arbitrary shell commands.
/// </summary>
public sealed class FastbootService : IFastbootService
{
    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(8);

    private static readonly HashSet<string> AllowedGetVarKeys = new(StringComparer.Ordinal)
    {
        "product",
        "unlocked",
        "current-slot",
        "slot-count",
        "version-bootloader"
    };

    private readonly IPlatformToolsLocator _locator;
    private readonly IProcessRunner _processRunner;
    private readonly IAppLogger _logger;

    public FastbootService(
        IPlatformToolsLocator locator,
        IProcessRunner processRunner,
        IAppLogger logger)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public PlatformToolLocation LocateExecutable() => _locator.LocateFastboot();

    public async Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new ProtocolStatusInfo(
                ProtocolName: "Fastboot",
                State: "Not Installed",
                Detail: location.SourceDescription,
                IsConfigured: false);
        }

        var version = await GetVersionAsync(cancellationToken).ConfigureAwait(false);
        return version.IsInstalled
            ? new ProtocolStatusInfo("Fastboot", "Ready", version.VersionText, true)
            : new ProtocolStatusInfo("Fastboot", "Error", version.ErrorMessage ?? "Unable to query Fastboot version.", true);
    }

    public async Task<FastbootVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new FastbootVersionInfo(
                IsInstalled: false,
                ExecutablePath: null,
                SourceDescription: location.SourceDescription,
                VersionText: "Unavailable",
                ErrorMessage: location.SourceDescription);
        }

        var result = await ExecuteFastbootAsync(location.ExecutablePath, ["--version"], cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            var err = result.ErrorMessage ?? FirstNonEmpty(result.StandardError, result.StandardOutput) ?? $"Exit code {result.ExitCode}";
            return new FastbootVersionInfo(false, location.ExecutablePath, location.SourceDescription, "Error", err);
        }

        var parsed = FastbootParser.ParseVersion(result.StandardOutput, result.StandardError);
        return new FastbootVersionInfo(true, location.ExecutablePath, location.SourceDescription, parsed);
    }

    public async Task<FastbootOperationResult> EnumerateDevicesAsync(
        bool fetchDetails = false,
        CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new FastbootOperationResult(false, location.SourceDescription, Array.Empty<FastbootDeviceInfo>());
        }

        var listResult = await ExecuteFastbootAsync(location.ExecutablePath, ["devices"], cancellationToken)
            .ConfigureAwait(false);

        if (!listResult.IsSuccess)
        {
            var msg = listResult.ErrorMessage ?? FirstNonEmpty(listResult.StandardError, listResult.StandardOutput) ?? "Fastboot enumeration failed.";
            _logger.LogError("Fastboot", $"devices failed ({listResult.Duration.TotalMilliseconds:0}ms): {msg}");
            return new FastbootOperationResult(false, msg, Array.Empty<FastbootDeviceInfo>());
        }

        var parsed = FastbootParser.ParseDevicesOutput(listResult.StandardOutput);
        if (!fetchDetails || parsed.Count == 0)
        {
            _logger.LogInfo("Fastboot", $"Fastboot scan completed ({listResult.Duration.TotalMilliseconds:0}ms). {parsed.Count} device(s) found.");
            return new FastbootOperationResult(true, $"{parsed.Count} Fastboot device(s) detected.", parsed);
        }

        var enriched = new List<FastbootDeviceInfo>(parsed.Count);
        foreach (var device in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var details = await ReadDeviceInfoInternalAsync(location.ExecutablePath, device.Serial, cancellationToken)
                .ConfigureAwait(false);
            if (details is not null)
            {
                enriched.Add(details);
            }
        }

        _logger.LogInfo("Fastboot", $"Fastboot scan completed ({listResult.Duration.TotalMilliseconds:0}ms). {enriched.Count} device(s) enumerated.");
        return new FastbootOperationResult(true, $"{enriched.Count} Fastboot device(s) detected.", enriched);
    }

    public async Task<FastbootDeviceInfo?> ReadDeviceInfoAsync(
        string serial,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serial))
        {
            return null;
        }

        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return null;
        }

        return await ReadDeviceInfoInternalAsync(location.ExecutablePath, serial.Trim(), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<FastbootDeviceInfo?> ReadDeviceInfoInternalAsync(
        string fastbootPath,
        string serial,
        CancellationToken cancellationToken)
    {
        var (productOk, product) = await GetAllowedVarAsync(fastbootPath, serial, "product", cancellationToken).ConfigureAwait(false);
        if (!productOk && product is null)
        {
            // Device disconnected or timed out waiting for device.
            return null;
        }

        var (_, unlockedRaw) = await GetAllowedVarAsync(fastbootPath, serial, "unlocked", cancellationToken).ConfigureAwait(false);
        var (_, currentSlot) = await GetAllowedVarAsync(fastbootPath, serial, "current-slot", cancellationToken).ConfigureAwait(false);
        var (_, slotCount) = await GetAllowedVarAsync(fastbootPath, serial, "slot-count", cancellationToken).ConfigureAwait(false);
        var (_, bootloaderVersion) = await GetAllowedVarAsync(fastbootPath, serial, "version-bootloader", cancellationToken).ConfigureAwait(false);

        return new FastbootDeviceInfo
        {
            Serial = serial,
            Mode = "fastboot",
            Product = product ?? "Unknown",
            UnlockedState = FastbootParser.FormatUnlockedState(unlockedRaw),
            CurrentSlot = currentSlot ?? "Unknown",
            SlotCount = slotCount ?? "Unknown",
            BootloaderVersion = bootloaderVersion ?? "Unknown",
            HasDetails = true
        };
    }

    private async Task<(bool Ok, string? Value)> GetAllowedVarAsync(
        string fastbootPath,
        string serial,
        string variableName,
        CancellationToken cancellationToken)
    {
        if (!AllowedGetVarKeys.Contains(variableName))
        {
            throw new InvalidOperationException($"Fastboot variable '{variableName}' is not in the Phase 2.3 allowlist.");
        }

        var result = await ExecuteFastbootAsync(
                fastbootPath,
                ["-s", serial, "getvar", variableName],
                cancellationToken)
            .ConfigureAwait(false);

        if (result.WasCancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        if (result.TimedOut || result.StartFailed)
        {
            _logger.LogWarning("Fastboot", $"getvar {variableName} failed for {serial}: {result.ErrorMessage}");
            return (false, null);
        }

        var combinedErr = $"{result.StandardError} {result.StandardOutput}";
        if (combinedErr.Contains("waiting for", StringComparison.OrdinalIgnoreCase) ||
            combinedErr.Contains("no devices", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("Fastboot", $"Device disconnected during getvar {variableName}: {serial}");
            return (false, null);
        }

        if (!result.IsSuccess)
        {
            // Some bootloaders return non-zero for an optional variable (e.g. current-slot on non-A/B devices).
            return (false, "Unknown");
        }

        var parsed = FastbootParser.ParseGetVarValue(variableName, result.StandardOutput, result.StandardError);
        return (true, parsed);
    }

    private Task<ProcessExecutionResult> ExecuteFastbootAsync(
        string fastbootPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken) =>
        _processRunner.ExecuteAsync(
            new ProcessExecutionOptions
            {
                FileName = fastbootPath,
                Arguments = arguments,
                Timeout = DefaultCommandTimeout
            },
            cancellationToken);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
