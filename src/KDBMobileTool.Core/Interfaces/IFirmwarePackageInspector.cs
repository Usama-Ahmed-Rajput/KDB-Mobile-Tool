using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Offline, read-only firmware package inspector.
/// Never executes, extracts to disk, or flashes firmware binaries.
/// </summary>
public interface IFirmwarePackageInspector
{
    Task<FirmwarePackageMetadata> InspectAsync(
        string filePath,
        CancellationToken cancellationToken = default);
}
