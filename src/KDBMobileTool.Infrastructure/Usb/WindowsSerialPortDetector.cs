using System.Management;
using System.Runtime.Versioning;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;
using KDBMobileTool.Core.Services;

namespace KDBMobileTool.Infrastructure.Usb;

/// <summary>
/// Read-only Windows WMI COM/serial port enumerator.
/// Queries PnP metadata without ever opening or writing to serial ports.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WmiSerialPortDetector : ISerialPortDetector
{
    private readonly IAppLogger _logger;

    public WmiSerialPortDetector(IAppLogger logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<SerialPortInfo>> EnumeratePortsAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await Task.Run<IReadOnlyList<SerialPortInfo>>(() =>
        {
            var ports = new List<SerialPortInfo>();

            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT Name, Caption, Description, DeviceID, Manufacturer FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");

                foreach (var obj in searcher.Get())
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var name = obj["Name"]?.ToString() ?? obj["Caption"]?.ToString() ?? string.Empty;
                    var portName = SerialPortAnalyzer.ExtractPortName(name);
                    if (string.IsNullOrWhiteSpace(portName))
                    {
                        continue;
                    }

                    var pnpId = obj["DeviceID"]?.ToString() ?? string.Empty;
                    var description = obj["Description"]?.ToString() ?? name;
                    var manufacturer = UsbIdParser.NormalizeOrUnknown(obj["Manufacturer"]?.ToString());
                    var (vid, pid) = UsbIdParser.ExtractVidPid(pnpId);
                    var category = SerialPortAnalyzer.CategorizePort(description, manufacturer, vid, pid);

                    ports.Add(new SerialPortInfo
                    {
                        PortName = portName,
                        Description = string.IsNullOrWhiteSpace(description) ? name : description,
                        PnpDeviceId = pnpId,
                        Manufacturer = manufacturer,
                        VendorId = vid,
                        ProductId = pid,
                        Category = category
                    });
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("COM", $"WMI serial port enumeration failed: {ex.Message}");
            }

            return ports;
        }, cancellationToken).ConfigureAwait(false);
    }
}
