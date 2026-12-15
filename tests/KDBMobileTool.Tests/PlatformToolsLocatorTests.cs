using KDBMobileTool.Infrastructure.Android;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class PlatformToolsLocatorTests
{
    [Fact]
    public void LocateAdb_RespectsPriorityOrder_SettingsFirst()
    {
        var settings = new FakeSettingsService();
        settings.Current.AdbExecutablePath = @"C:\Custom\adb.exe";

        var bundled = Path.Combine(@"C:\App", "Tools", "platform-tools", "adb.exe");
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"C:\Custom\adb.exe",
            bundled
        };

        var locator = new PlatformToolsLocator(
            settings,
            existing.Contains,
            appBaseDirectory: @"C:\App",
            pathEnv: @"C:\PathTools",
            localAppData: @"C:\LocalApp");

        var result = locator.LocateAdb();
        Assert.True(result.IsFound);
        Assert.Equal(@"C:\Custom\adb.exe", result.ExecutablePath);
        Assert.Equal("Configured in Settings", result.SourceDescription);
    }

    [Fact]
    public void LocateAdb_FallsBackToBundledTools_ThenPath_ThenLocalAppData()
    {
        var settings = new FakeSettingsService();
        var bundled = Path.Combine(@"C:\App", "Tools", "platform-tools", "adb.exe");
        var pathExe = Path.Combine(@"C:\PathTools", "adb.exe");
        var sdkExe = Path.Combine(@"C:\LocalApp", "Android", "Sdk", "platform-tools", "adb.exe");

        // 1. Bundled Tools\platform-tools
        var locatorBundled = new PlatformToolsLocator(
            settings,
            p => p.Equals(bundled, StringComparison.OrdinalIgnoreCase) || p.Equals(pathExe, StringComparison.OrdinalIgnoreCase),
            appBaseDirectory: @"C:\App",
            pathEnv: @"C:\PathTools",
            localAppData: @"C:\LocalApp");
        Assert.Equal(bundled, locatorBundled.LocateAdb().ExecutablePath);

        // 2. Windows PATH
        var locatorPath = new PlatformToolsLocator(
            settings,
            p => p.Equals(pathExe, StringComparison.OrdinalIgnoreCase) || p.Equals(sdkExe, StringComparison.OrdinalIgnoreCase),
            appBaseDirectory: @"C:\App",
            pathEnv: @"C:\PathTools",
            localAppData: @"C:\LocalApp");
        Assert.Equal(pathExe, locatorPath.LocateAdb().ExecutablePath);

        // 3. LocalAppData Android SDK
        var locatorSdk = new PlatformToolsLocator(
            settings,
            p => p.Equals(sdkExe, StringComparison.OrdinalIgnoreCase),
            appBaseDirectory: @"C:\App",
            pathEnv: @"C:\PathTools",
            localAppData: @"C:\LocalApp");
        Assert.Equal(sdkExe, locatorSdk.LocateAdb().ExecutablePath);
    }

    [Fact]
    public void LocateAdb_ReturnsNotFound_WhenMissingEverywhere()
    {
        var locator = new PlatformToolsLocator(
            new FakeSettingsService(),
            _ => false,
            appBaseDirectory: @"C:\App",
            pathEnv: string.Empty,
            localAppData: @"C:\LocalApp");

        var result = locator.LocateAdb();
        Assert.False(result.IsFound);
        Assert.Null(result.ExecutablePath);
    }
}
