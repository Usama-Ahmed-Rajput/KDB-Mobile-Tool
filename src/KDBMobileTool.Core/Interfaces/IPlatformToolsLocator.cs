using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.Interfaces;

/// <summary>
/// Locates Android Platform-Tools executables (adb.exe, fastboot.exe) using configured and standard paths.
/// Never downloads or installs tools silently.
/// </summary>
public interface IPlatformToolsLocator
{
    PlatformToolLocation LocateAdb();
    PlatformToolLocation LocateFastboot();
}
