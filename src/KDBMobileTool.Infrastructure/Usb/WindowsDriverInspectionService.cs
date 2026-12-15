using System.Diagnostics;
using System.Management;
using System.Runtime.Versioning;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Infrastructure.Usb;

/// <summary>
/// Abstracts raw WMI PnP and signed-driver queries for deterministic unit testing.
/// </summary>
public interface IRawWmiDriverProvider
{
    Task<(IReadOnlyList<RawPnpDeviceRecord> PnpDevices, IReadOnlyList<RawSignedDriverRecord> SignedDrivers)> QueryAsync(
        CancellationToken cancellationToken);
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRawWmiDriverProvider : IRawWmiDriverProvider
{
    public Task<(IReadOnlyList<RawPnpDeviceRecord> PnpDevices, IReadOnlyList<RawSignedDriverRecord> SignedDrivers)> QueryAsync(
        CancellationToken cancellationToken) =>
        Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pnpDevices = QueryPnpEntities(cancellationToken);
            var signedDrivers = QuerySignedDrivers(cancellationToken);
            return (pnpDevices, signedDrivers);
        }, cancellationToken);

    private static IReadOnlyList<RawPnpDeviceRecord> QueryPnpEntities(CancellationToken cancellationToken)
    {
        var list = new List<RawPnpDeviceRecord>();
        var query = new SelectQuery(
            "Win32_PnPEntity",
            "PNPDeviceID LIKE 'USB%'",
            ["PNPDeviceID", "Name", "Description", "Manufacturer", "HardwareID", "CompatibleID", "PNPClass", "Service", "ConfigManagerErrorCode", "Status"]);

        using var searcher = new ManagementObjectSearcher(query);
        using var collection = searcher.Get();

        foreach (ManagementBaseObject item in collection)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (item)
            {
                var deviceId = item["PNPDeviceID"]?.ToString();
                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    continue;
                }

                uint? errorCode = null;
                if (item["ConfigManagerErrorCode"] is uint code)
                {
                    errorCode = code;
                }
                else if (uint.TryParse(item["ConfigManagerErrorCode"]?.ToString(), out var parsed))
                {
                    errorCode = parsed;
                }

                list.Add(new RawPnpDeviceRecord(
                    DeviceId: deviceId,
                    Name: item["Name"]?.ToString(),
                    Description: item["Description"]?.ToString(),
                    Manufacturer: item["Manufacturer"]?.ToString(),
                    HardwareId: ExtractFirstString(item["HardwareID"]),
                    CompatibleIds: ExtractStringArray(item["CompatibleID"]),
                    PnpClass: item["PNPClass"]?.ToString(),
                    Service: item["Service"]?.ToString(),
                    ConfigManagerErrorCode: errorCode,
                    Status: item["Status"]?.ToString()));
            }
        }

        return list;
    }

    private static IReadOnlyList<RawSignedDriverRecord> QuerySignedDrivers(CancellationToken cancellationToken)
    {
        var list = new List<RawSignedDriverRecord>();
        var query = new SelectQuery(
            "Win32_PnPSignedDriver",
            "DeviceID LIKE 'USB%'",
            ["DeviceID", "DriverProviderName", "DriverVersion", "DriverDate", "InfName", "IsSigned", "Signer"]);

        using var searcher = new ManagementObjectSearcher(query);
        using var collection = searcher.Get();

        foreach (ManagementBaseObject item in collection)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (item)
            {
                var deviceId = item["DeviceID"]?.ToString();
                if (string.IsNullOrWhiteSpace(deviceId))
                {
                    continue;
                }

                bool? isSigned = item["IsSigned"] is bool b ? b : null;

                list.Add(new RawSignedDriverRecord(
                    DeviceId: deviceId,
                    DriverProviderName: item["DriverProviderName"]?.ToString(),
                    DriverVersion: item["DriverVersion"]?.ToString(),
                    DriverDate: item["DriverDate"]?.ToString(),
                    InfName: item["InfName"]?.ToString(),
                    IsSigned: isSigned,
                    Signer: item["Signer"]?.ToString()));
            }
        }

        return list;
    }

    private static string? ExtractFirstString(object? value) =>
        value is string[] arr && arr.Length > 0 ? arr[0] : value?.ToString();

    private static IReadOnlyList<string> ExtractStringArray(object? value)
    {
        if (value is string[] arr && arr.Length > 0)
        {
            return arr.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        }

        var s = value?.ToString();
        return string.IsNullOrWhiteSpace(s) ? Array.Empty<string>() : [s];
    }
}

/// <summary>
/// Read-only Windows WMI driver inspection service.
/// </summary>
public sealed class WindowsDriverInspectionService : IDriverInspectionService
{
    private readonly IRawWmiDriverProvider _provider;
    private readonly DriverInspectionAnalyzer _analyzer;
    private readonly IAppLogger _logger;

    public WindowsDriverInspectionService(
        IMobileDeviceClassifier classifier,
        IAppLogger logger,
        IRawWmiDriverProvider? provider = null)
    {
        _analyzer = new DriverInspectionAnalyzer(classifier ?? throw new ArgumentNullException(nameof(classifier)));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _provider = provider ?? (OperatingSystem.IsWindows()
            ? new WindowsRawWmiDriverProvider()
            : throw new PlatformNotSupportedException("Windows WMI driver inspection requires Windows."));
    }

    public async Task<DriverInspectionResult> InspectDriversAsync(
        bool includeAllUsb = false,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInfo("Drivers", "Starting Windows USB driver inspection scan.");

        try
        {
            var (pnpDevices, signedDrivers) = await _provider.QueryAsync(cancellationToken).ConfigureAwait(false);
            var drivers = _analyzer.Analyze(pnpDevices, signedDrivers, includeAllUsb);
            sw.Stop();

            var result = new DriverInspectionResult(
                Success: true,
                Message: $"Inspected {drivers.Count} device driver(s) in {sw.ElapsedMilliseconds}ms.",
                Duration: sw.Elapsed,
                Drivers: drivers);

            _logger.LogInfo("Drivers",
                $"Driver scan completed ({sw.ElapsedMilliseconds}ms). Total={result.TotalDevices}, Healthy={result.HealthyCount}, Missing={result.MissingCount}, Problematic={result.ProblematicCount}.");

            foreach (var issue in drivers.Where(d => d.Status.Health != DriverHealthStatus.Healthy))
            {
                _logger.LogWarning("Drivers", $"{issue.DeviceName} ({issue.OemCategory}): {issue.Status.StatusText}");
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogDebug("Drivers", "Driver inspection scan was cancelled.");
            throw;
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError("Drivers", "Windows driver inspection failed.", ex);
            return new DriverInspectionResult(
                Success: false,
                Message: $"Driver inspection failed: {ex.Message}",
                Duration: sw.Elapsed,
                Drivers: Array.Empty<DriverInfo>());
        }
    }

    public string BuildDiagnosticReport(DriverInspectionResult result) =>
        DriverInspectionAnalyzer.BuildDiagnosticReport(result);
}
