using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Infrastructure.Android;

/// <summary>
/// Real ADB service executing strictly allowlisted read-only commands via <see cref="IProcessRunner"/>.
/// Never executes arbitrary shell commands or hardcodes executable paths.
/// </summary>
public sealed class AdbService : IAdbService
{
    private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ServerCommandTimeout = TimeSpan.FromSeconds(15);

    private static readonly HashSet<string> AllowedGetPropKeys = new(StringComparer.Ordinal)
    {
        "ro.product.manufacturer",
        "ro.product.model",
        "ro.product.device",
        "ro.build.version.release",
        "ro.build.version.sdk",
        "ro.board.platform",
        "ro.hardware",
        "ro.boot.hardware"
    };

    private readonly IPlatformToolsLocator _locator;
    private readonly IProcessRunner _processRunner;
    private readonly IAppLogger _logger;

    public AdbService(
        IPlatformToolsLocator locator,
        IProcessRunner processRunner,
        IAppLogger logger)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public PlatformToolLocation LocateExecutable() => _locator.LocateAdb();

    public async Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new ProtocolStatusInfo(
                ProtocolName: "ADB",
                State: "Not Installed",
                Detail: location.SourceDescription,
                IsConfigured: false);
        }

        var version = await GetVersionAsync(cancellationToken).ConfigureAwait(false);
        return version.IsInstalled
            ? new ProtocolStatusInfo("ADB", "Ready", version.VersionText, true)
            : new ProtocolStatusInfo("ADB", "Error", version.ErrorMessage ?? "Unable to query ADB version.", true);
    }

    public async Task<AdbVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new AdbVersionInfo(
                IsInstalled: false,
                ExecutablePath: null,
                SourceDescription: location.SourceDescription,
                VersionText: "Unavailable",
                ErrorMessage: location.SourceDescription);
        }

        var result = await ExecuteAdbAsync(location.ExecutablePath, ["version"], DefaultCommandTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            var err = result.ErrorMessage ?? FirstNonEmpty(result.StandardError, result.StandardOutput) ?? $"Exit code {result.ExitCode}";
            return new AdbVersionInfo(false, location.ExecutablePath, location.SourceDescription, "Error", err);
        }

        var parsedVersion = AdbParser.ParseVersion(result.StandardOutput);
        return new AdbVersionInfo(true, location.ExecutablePath, location.SourceDescription, parsedVersion);
    }

    public async Task<AdbOperationResult> StartServerAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new AdbOperationResult(false, location.SourceDescription, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        var result = await ExecuteAdbAsync(location.ExecutablePath, ["start-server"], ServerCommandTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            var msg = result.ErrorMessage ?? FirstNonEmpty(result.StandardError, result.StandardOutput) ?? "Failed to start ADB server.";
            _logger.LogError("ADB", $"start-server failed ({result.Duration.TotalMilliseconds:0}ms): {msg}");
            return new AdbOperationResult(false, msg, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        _logger.LogInfo("ADB", $"ADB server started ({result.Duration.TotalMilliseconds:0}ms).");
        return new AdbOperationResult(true, "ADB server is running.", Array.Empty<AdbDeviceInfo>(), IsServerRunning: true);
    }

    public async Task<AdbOperationResult> StopServerAsync(CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new AdbOperationResult(false, location.SourceDescription, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        var result = await ExecuteAdbAsync(location.ExecutablePath, ["kill-server"], ServerCommandTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!result.IsSuccess)
        {
            var msg = result.ErrorMessage ?? FirstNonEmpty(result.StandardError, result.StandardOutput) ?? "Failed to stop ADB server.";
            _logger.LogError("ADB", $"kill-server failed ({result.Duration.TotalMilliseconds:0}ms): {msg}");
            return new AdbOperationResult(false, msg, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        _logger.LogInfo("ADB", $"ADB server stopped ({result.Duration.TotalMilliseconds:0}ms).");
        return new AdbOperationResult(true, "ADB server stopped.", Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
    }

    public async Task<AdbOperationResult> EnumerateDevicesAsync(
        bool fetchProperties = true,
        CancellationToken cancellationToken = default)
    {
        var location = LocateExecutable();
        if (!location.IsFound || string.IsNullOrWhiteSpace(location.ExecutablePath))
        {
            return new AdbOperationResult(false, location.SourceDescription, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        var listResult = await ExecuteAdbAsync(location.ExecutablePath, ["devices", "-l"], ServerCommandTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!listResult.IsSuccess)
        {
            var msg = listResult.ErrorMessage ?? FirstNonEmpty(listResult.StandardError, listResult.StandardOutput) ?? "ADB device enumeration failed.";
            _logger.LogError("ADB", $"devices -l failed ({listResult.Duration.TotalMilliseconds:0}ms): {msg}");
            return new AdbOperationResult(false, msg, Array.Empty<AdbDeviceInfo>(), IsServerRunning: false);
        }

        var parsed = AdbParser.ParseDevicesOutput(listResult.StandardOutput);
        if (!fetchProperties || parsed.Count == 0)
        {
            _logger.LogInfo("ADB", $"ADB scan completed ({listResult.Duration.TotalMilliseconds:0}ms). {parsed.Count} device(s) found.");
            return new AdbOperationResult(true, $"{parsed.Count} ADB device(s) detected.", parsed, IsServerRunning: true);
        }

        var enriched = new List<AdbDeviceInfo>(parsed.Count);
        foreach (var device in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!device.IsAuthorized)
            {
                // Never query properties or treat unauthorized/offline devices as fully connected.
                enriched.Add(device);
                continue;
            }

            var updated = await EnrichAuthorizedDeviceAsync(location.ExecutablePath, device, cancellationToken)
                .ConfigureAwait(false);
            if (updated is not null)
            {
                enriched.Add(updated);
            }
        }

        _logger.LogInfo("ADB", $"ADB scan completed ({listResult.Duration.TotalMilliseconds:0}ms). {enriched.Count} device(s) enumerated.");
        return new AdbOperationResult(true, $"{enriched.Count} ADB device(s) detected.", enriched, IsServerRunning: true);
    }

    private async Task<AdbDeviceInfo?> EnrichAuthorizedDeviceAsync(
        string adbPath,
        AdbDeviceInfo device,
        CancellationToken cancellationToken)
    {
        // Verify device is still attached via allowlisted get-serialno.
        var serialCheck = await ExecuteAdbAsync(adbPath, ["-s", device.Serial, "get-serialno"], DefaultCommandTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (!serialCheck.IsSuccess)
        {
            if (serialCheck.WasCancelled)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            var errText = $"{serialCheck.StandardError} {serialCheck.ErrorMessage}";
            if (errText.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                errText.Contains("offline", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogWarning("ADB", $"Device disconnected or went offline during property query: {device.Serial}");
                return null;
            }

            return device;
        }

        var manufacturer = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.product.manufacturer", cancellationToken).ConfigureAwait(false);
        var model = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.product.model", cancellationToken).ConfigureAwait(false);
        var codename = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.product.device", cancellationToken).ConfigureAwait(false);
        var androidVersion = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.build.version.release", cancellationToken).ConfigureAwait(false);
        var sdkVersion = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.build.version.sdk", cancellationToken).ConfigureAwait(false);
        var boardPlatform = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.board.platform", cancellationToken).ConfigureAwait(false);
        var hardware = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.hardware", cancellationToken).ConfigureAwait(false);
        var bootHardware = await GetAllowedPropertyAsync(adbPath, device.Serial, "ro.boot.hardware", cancellationToken).ConfigureAwait(false);

        return device with
        {
            Manufacturer = manufacturer,
            Model = model == "Unknown" ? device.Model : model,
            DeviceCodename = codename == "Unknown" ? device.DeviceCodename : codename,
            AndroidVersion = androidVersion,
            SdkVersion = sdkVersion,
            BoardPlatform = boardPlatform,
            Hardware = hardware,
            BootHardware = bootHardware
        };
    }

    private async Task<string> GetAllowedPropertyAsync(
        string adbPath,
        string serial,
        string propertyKey,
        CancellationToken cancellationToken)
    {
        if (!AllowedGetPropKeys.Contains(propertyKey))
        {
            throw new InvalidOperationException($"Property '{propertyKey}' is not in the Phase 2.2 allowlist.");
        }

        var result = await ExecuteAdbAsync(
                adbPath,
                ["-s", serial, "shell", "getprop", propertyKey],
                DefaultCommandTimeout,
                cancellationToken)
            .ConfigureAwait(false);

        if (result.WasCancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        return result.IsSuccess
            ? AdbParser.NormalizePropertyValue(result.StandardOutput)
            : "Unknown";
    }

    private Task<ProcessExecutionResult> ExecuteAdbAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        _processRunner.ExecuteAsync(
            new ProcessExecutionOptions
            {
                FileName = adbPath,
                Arguments = arguments,
                Timeout = timeout
            },
            cancellationToken);

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
