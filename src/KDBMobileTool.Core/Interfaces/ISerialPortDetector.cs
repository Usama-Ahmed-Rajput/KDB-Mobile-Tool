using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Read-only Windows COM/serial port enumeration boundary.
/// Never opens, writes to, or communicates with low-level bootloader ports.
/// </summary>
public interface ISerialPortDetector
{
    Task<IReadOnlyList<SerialPortInfo>> EnumeratePortsAsync(CancellationToken cancellationToken = default);
}
