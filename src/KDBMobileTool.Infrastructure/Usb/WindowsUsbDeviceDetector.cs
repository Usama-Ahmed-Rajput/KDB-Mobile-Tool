using System.Management;
using System.Runtime.Versioning;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Infrastructure.Usb;

/// <summary>
/// Windows WMI-based USB device enumerator and real-time arrival/removal watcher.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsUsbDeviceDetector : IUsbDeviceDetector
{
    private static readonly HashSet<string> GenericHubServices = new(StringComparer.OrdinalIgnoreCase)
    {
        "usbhub",
        "usbhub3",
        "usbxhci",
        "usbehci",
        "usbuhci",
        "usbohci"
    };

    private readonly object _watcherLock = new();
    private ManagementEventWatcher? _arrivalWatcher;
    private ManagementEventWatcher? _removalWatcher;
    private bool _disposed;

    public event EventHandler<UsbDeviceInfo>? DeviceArrived;
    public event EventHandler<string>? DeviceRemoved;
    public event EventHandler<string>? DetectionError;

    public Task<IReadOnlyList<UsbDeviceInfo>> EnumerateDevicesAsync(
        bool includeGenericHubs,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        return Task.Run<IReadOnlyList<UsbDeviceInfo>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var results = new List<UsbDeviceInfo>();
            var query = new SelectQuery(
                "Win32_PnPEntity",
                "PNPDeviceID LIKE 'USB%'",
                ["Name", "Description", "Manufacturer", "HardwareID", "CompatibleID", "PNPDeviceID", "PNPClass", "Service", "Status"]);

            using var searcher = new ManagementObjectSearcher(query);
            using var collection = searcher.Get();

            foreach (ManagementBaseObject item in collection)
            {
                cancellationToken.ThrowIfCancellationRequested();
                using (item)
                {
                    var device = MapFromWmi(item);
                    if (device is null)
                    {
                        continue;
                    }

                    if (!includeGenericHubs && IsGenericUsbHubOrController(device))
                    {
                        continue;
                    }

                    results.Add(device);
                }
            }

            return results;
        }, cancellationToken);
    }

    public void StartMonitoring()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_watcherLock)
        {
            if (_arrivalWatcher is not null || _removalWatcher is not null)
            {
                return;
            }

            var arrivalQuery = new WqlEventQuery(
                "__InstanceCreationEvent",
                TimeSpan.FromSeconds(1),
                "TargetInstance ISA 'Win32_PnPEntity' AND TargetInstance.PNPDeviceID LIKE 'USB%'");

            var removalQuery = new WqlEventQuery(
                "__InstanceDeletionEvent",
                TimeSpan.FromSeconds(1),
                "TargetInstance ISA 'Win32_PnPEntity' AND TargetInstance.PNPDeviceID LIKE 'USB%'");

            try
            {
                _arrivalWatcher = new ManagementEventWatcher(arrivalQuery);
                _arrivalWatcher.EventArrived += OnWmiArrival;
                _arrivalWatcher.Start();

                _removalWatcher = new ManagementEventWatcher(removalQuery);
                _removalWatcher.EventArrived += OnWmiRemoval;
                _removalWatcher.Start();
            }
            catch
            {
                DisposeWatcher(ref _arrivalWatcher, OnWmiArrival);
                DisposeWatcher(ref _removalWatcher, OnWmiRemoval);
                throw;
            }
        }
    }

    public void StopMonitoring()
    {
        lock (_watcherLock)
        {
            DisposeWatcher(ref _arrivalWatcher, OnWmiArrival);
            DisposeWatcher(ref _removalWatcher, OnWmiRemoval);
        }
    }

    private void OnWmiArrival(object sender, EventArrivedEventArgs e)
    {
        try
        {
            if (e.NewEvent["TargetInstance"] is not ManagementBaseObject target)
            {
                return;
            }

            using (target)
            {
                var device = MapFromWmi(target);
                if (device is not null && !IsGenericUsbHubOrController(device))
                {
                    DeviceArrived?.Invoke(this, device);
                }
            }
        }
        catch (Exception ex)
        {
            DetectionError?.Invoke(this, $"USB arrival event error: {ex.Message}");
        }
    }

    private void OnWmiRemoval(object sender, EventArrivedEventArgs e)
    {
        try
        {
            if (e.NewEvent["TargetInstance"] is not ManagementBaseObject target)
            {
                return;
            }

            using (target)
            {
                var pnpDeviceId = target["PNPDeviceID"]?.ToString();
                if (!string.IsNullOrWhiteSpace(pnpDeviceId))
                {
                    DeviceRemoved?.Invoke(this, pnpDeviceId);
                }
            }
        }
        catch (Exception ex)
        {
            DetectionError?.Invoke(this, $"USB removal event error: {ex.Message}");
        }
    }

    private static UsbDeviceInfo? MapFromWmi(ManagementBaseObject obj)
    {
        var deviceId = obj["PNPDeviceID"]?.ToString();
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        var rawName = obj["Name"]?.ToString() ?? obj["Description"]?.ToString();
        var rawDescription = obj["Description"]?.ToString();
        var manufacturer = obj["Manufacturer"]?.ToString();
        var hardwareId = ExtractFirstString(obj["HardwareID"]);
        var compatibleIds = ExtractStringArray(obj["CompatibleID"]);
        var pnpClass = obj["PNPClass"]?.ToString();
        var service = obj["Service"]?.ToString();
        var rawStatus = obj["Status"]?.ToString();

        var (vid, pid) = UsbIdParser.ExtractVidPid(deviceId);
        if (vid is null && pid is null)
        {
            (vid, pid) = UsbIdParser.ExtractVidPid(hardwareId);
        }

        return new UsbDeviceInfo
        {
            DeviceId = deviceId,
            Name = UsbIdParser.NormalizeOrUnknown(rawName),
            Description = UsbIdParser.NormalizeOrUnknown(rawDescription),
            Manufacturer = UsbIdParser.NormalizeOrUnknown(manufacturer),
            HardwareId = UsbIdParser.NormalizeOrUnknown(hardwareId),
            CompatibleIds = compatibleIds,
            PnpClass = UsbIdParser.NormalizeOrUnknown(pnpClass),
            Service = UsbIdParser.NormalizeOrUnknown(service),
            VendorId = vid,
            ProductId = pid,
            Status = MapStatus(rawStatus),
            ConnectionType = DeviceConnectionType.Usb,
            DetectedAt = DateTimeOffset.Now
        };
    }

    private static string? ExtractFirstString(object? value)
    {
        if (value is string[] array && array.Length > 0)
        {
            return array[0];
        }

        return value?.ToString();
    }

    private static IReadOnlyList<string> ExtractStringArray(object? value)
    {
        if (value is string[] array && array.Length > 0)
        {
            return array.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray();
        }

        var single = value?.ToString();
        return string.IsNullOrWhiteSpace(single) ? Array.Empty<string>() : [single];
    }

    private static DeviceStatus MapStatus(string? wmiStatus)
    {
        if (string.IsNullOrWhiteSpace(wmiStatus))
        {
            return DeviceStatus.Unknown;
        }

        return wmiStatus.Equals("OK", StringComparison.OrdinalIgnoreCase)
            ? DeviceStatus.Connected
            : DeviceStatus.Error;
    }

    private static bool IsGenericUsbHubOrController(UsbDeviceInfo device)
    {
        if (device.DeviceId.StartsWith("USB\\ROOT_HUB", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return GenericHubServices.Contains(device.Service);
    }

    private static void DisposeWatcher(
        ref ManagementEventWatcher? watcher,
        EventArrivedEventHandler handler)
    {
        if (watcher is null)
        {
            return;
        }

        try
        {
            watcher.EventArrived -= handler;
            watcher.Stop();
            watcher.Dispose();
        }
        catch
        {
            // Ignore WMI teardown exceptions during shutdown.
        }
        finally
        {
            watcher = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopMonitoring();
    }
}
