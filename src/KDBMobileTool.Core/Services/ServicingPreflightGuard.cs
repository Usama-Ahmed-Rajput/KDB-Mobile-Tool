using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Services;

/// <summary>
/// Evaluates mandatory preflight safety gates before any servicing workflow can proceed.
/// Blocks all write/flash operations in Phase 3.6 and records a sanitized audit entry.
/// </summary>
public sealed class ServicingPreflightGuard : IServicingPreflightGuard
{
    private readonly IServicingAuditLogger _auditLogger;
    private readonly IAppLogger _appLogger;

    public ServicingPreflightGuard(
        IServicingAuditLogger auditLogger,
        IAppLogger appLogger)
    {
        _auditLogger = auditLogger ?? throw new ArgumentNullException(nameof(auditLogger));
        _appLogger = appLogger ?? throw new ArgumentNullException(nameof(appLogger));
    }

    public async Task<ServicingPreflightResult> EvaluateAsync(
        ServicingPreflightRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var now = DateTimeOffset.UtcNow;
        var gates = new List<PreflightGateCheck>();
        var device = request.TargetDevice;

        // 1. Device Identity Lock
        if (device is null || device.ConnectionMode == UnifiedConnectionMode.Disconnected)
        {
            gates.Add(new PreflightGateCheck(
                "GATE-DEV",
                "Device Identity Lock",
                PreflightGateStatus.Blocked,
                "No connected mobile device to lock onto.",
                "Connect a mobile device with a USB data cable."));
        }
        else
        {
            gates.Add(new PreflightGateCheck(
                "GATE-DEV",
                "Device Identity Lock",
                PreflightGateStatus.Passed,
                $"Locked to {device.DisplayName} ({device.SerialNumber})."));
        }

        // 2. Driver Health Gate
        if (device?.DriverInfo is not null && device.DriverInfo.Status.Health != DriverHealthStatus.Healthy)
        {
            gates.Add(new PreflightGateCheck(
                "GATE-DRV",
                "Driver Health",
                PreflightGateStatus.Blocked,
                $"Driver issue detected: {device.DriverInfo.Status.StatusText}.",
                device.DriverInfo.Guidance?.InstallSteps ?? "Install official OEM USB drivers and re-scan."));
        }
        else if (device is not null && device.DriverInfo is null)
        {
            gates.Add(new PreflightGateCheck(
                "GATE-DRV",
                "Driver Health",
                PreflightGateStatus.Warning,
                "Driver health has not been scanned for this endpoint.",
                "Run Scan Drivers in the Drivers tab to verify driver signatures."));
        }
        else if (device is not null)
        {
            gates.Add(new PreflightGateCheck(
                "GATE-DRV",
                "Driver Health",
                PreflightGateStatus.Passed,
                $"Healthy ({device.DriverInfo!.DriverProvider} {device.DriverInfo.DriverVersion})."));
        }

        // 3. Transport / Authorization Gate
        if (device is not null)
        {
            if (device.ConnectionMode is UnifiedConnectionMode.AdbUnauthorized or UnifiedConnectionMode.AdbOffline)
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-ADB",
                    "Transport Authorization",
                    PreflightGateStatus.Blocked,
                    $"ADB transport is {device.AdbStatusDisplay}.",
                    device.ConnectionMode == UnifiedConnectionMode.AdbUnauthorized
                        ? "Accept the 'Allow USB debugging' RSA prompt on the device."
                        : "Reconnect USB cable or restart ADB server."));
            }
            else
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-ADB",
                    "Transport Authorization",
                    PreflightGateStatus.Passed,
                    $"Transport mode ready ({device.ConnectionModeDisplay})."));
            }
        }

        // 4. Firmware Compatibility Gate
        if (request.Firmware is not null)
        {
            if (!request.Firmware.IsValidPackage)
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-FW",
                    "Firmware Package",
                    PreflightGateStatus.Blocked,
                    $"Firmware '{request.Firmware.FileName}' failed inspection ({request.Firmware.IntegrityStatus}).",
                    "Select a valid, uncorrupted firmware package."));
            }
            else if (request.Compatibility?.Verdict == CompatibilityVerdict.Incompatible)
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-FW",
                    "Firmware Compatibility",
                    PreflightGateStatus.Blocked,
                    request.Compatibility.Explanation,
                    "Do not use mismatched firmware on this device."));
            }
            else if (request.Compatibility?.Verdict is CompatibilityVerdict.Warning or CompatibilityVerdict.InsufficientData)
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-FW",
                    "Firmware Compatibility",
                    PreflightGateStatus.Warning,
                    request.Compatibility.Explanation,
                    "Verify missing device/package fields before proceeding."));
            }
            else
            {
                gates.Add(new PreflightGateCheck(
                    "GATE-FW",
                    "Firmware Compatibility",
                    PreflightGateStatus.Passed,
                    request.Compatibility?.Explanation ?? "Package validated."));
            }
        }

        // 5. Phase Boundary / Servicing Authorization Gate
        if (!request.IsReadOnlyOperation)
        {
            gates.Add(new PreflightGateCheck(
                "GATE-AUTH",
                "Servicing Authorization",
                PreflightGateStatus.Blocked,
                "Write/flash servicing operations are disabled in Phase 3.6 (Phase 4+).",
                "Only read-only diagnostics and offline firmware inspection are permitted."));
        }
        else
        {
            gates.Add(new PreflightGateCheck(
                "GATE-AUTH",
                "Servicing Authorization",
                PreflightGateStatus.Passed,
                "Read-only diagnostic/inspection scope authorized."));
        }

        var hasBlocked = gates.Any(g => g.Status == PreflightGateStatus.Blocked);
        var hasWarning = gates.Any(g => g.Status == PreflightGateStatus.Warning);
        var overall = hasBlocked
            ? PreflightGateStatus.Blocked
            : hasWarning
                ? PreflightGateStatus.Warning
                : PreflightGateStatus.Passed;

        var canProceed = !hasBlocked;
        var summary = canProceed
            ? overall == PreflightGateStatus.Warning
                ? $"Preflight passed with warnings for '{request.OperationName}'."
                : $"All preflight gates passed for '{request.OperationName}'."
            : $"Preflight blocked ({gates.Count(g => g.Status == PreflightGateStatus.Blocked)} gate(s)): " +
              string.Join(" ", gates.Where(g => g.Status == PreflightGateStatus.Blocked).Select(g => g.Summary));

        var result = new ServicingPreflightResult
        {
            CanProceed = canProceed,
            OverallStatus = overall,
            LockedDeviceStableId = device?.StableId ?? "None",
            LockedDeviceSerial = device?.SerialNumber ?? "Unknown",
            Gates = gates,
            Summary = summary,
            EvaluatedAt = now
        };

        await _auditLogger.RecordAsync(new ServicingAuditEntry(
            Guid.NewGuid().ToString("N"),
            now,
            request.OperationName,
            result.LockedDeviceStableId,
            device?.DisplayName ?? "No Device",
            overall,
            summary), cancellationToken).ConfigureAwait(false);

        _appLogger.LogInfo("Preflight", $"Evaluated '{request.OperationName}': {overall} (CanProceed={canProceed}).");
        return result;
    }
}
