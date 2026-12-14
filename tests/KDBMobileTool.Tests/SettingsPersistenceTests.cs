using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;
using KDBMobileTool.Infrastructure.Logging;
using KDBMobileTool.Infrastructure.Services;
using KDBMobileTool.Tests.Fakes;

namespace KDBMobileTool.Tests;

public sealed class SettingsPersistenceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"kdb-settings-test-{Guid.NewGuid():N}");

    public SettingsPersistenceTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void MissingSettingsFile_UsesSafeDefaults_WithoutCrashing()
    {
        var logger = new FileAppLogger(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "settings.json");

        var service = new JsonSettingsService(logger, settingsPath);

        Assert.True(service.Current.AutoRefreshOnUsbChange);
        Assert.False(service.Current.IncludeGenericUsbControllers);
        Assert.True(service.Current.EnableDebugLogging);
        Assert.Null(service.Current.AdbExecutablePath);
        Assert.Null(service.Current.FastbootExecutablePath);
        Assert.False(File.Exists(settingsPath));
    }

    [Fact]
    public void SaveAndReload_PersistsAllUserPreferences()
    {
        var logger = new FileAppLogger(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "settings.json");

        var service = new JsonSettingsService(logger, settingsPath);
        service.Current.AutoRefreshOnUsbChange = false;
        service.Current.IncludeGenericUsbControllers = true;
        service.Current.EnableDebugLogging = false;
        service.Current.AdbExecutablePath = @"C:\Tools\adb.exe";
        service.Current.FastbootExecutablePath = @"C:\Tools\fastboot.exe";

        var saved = service.TrySave(out var error);
        Assert.True(saved);
        Assert.Null(error);
        Assert.True(File.Exists(settingsPath));

        // Atomic save leaves no leftover .tmp files
        var tempFiles = Directory.GetFiles(_tempDir, "*.tmp");
        Assert.Empty(tempFiles);

        var reloaded = new JsonSettingsService(logger, settingsPath);
        Assert.False(reloaded.Current.AutoRefreshOnUsbChange);
        Assert.True(reloaded.Current.IncludeGenericUsbControllers);
        Assert.False(reloaded.Current.EnableDebugLogging);
        Assert.Equal(@"C:\Tools\adb.exe", reloaded.Current.AdbExecutablePath);
        Assert.Equal(@"C:\Tools\fastboot.exe", reloaded.Current.FastbootExecutablePath);
    }

    [Fact]
    public void CorruptJson_FallsBackToDefaults_AndDoesNotOverwriteFile()
    {
        var logger = new FileAppLogger(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "settings.json");
        const string corruptContent = "{ invalid json !!!";
        File.WriteAllText(settingsPath, corruptContent);

        var service = new JsonSettingsService(logger, settingsPath);

        Assert.True(service.Current.AutoRefreshOnUsbChange);
        Assert.Null(service.Current.AdbExecutablePath);
        Assert.Equal(corruptContent, File.ReadAllText(settingsPath));
    }

    [Fact]
    public void SettingsViewModel_RejectsInvalidExecutablePaths_BeforeSaving()
    {
        var logger = new FileAppLogger(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "settings.json");
        var settingsService = new JsonSettingsService(logger, settingsPath);
        using var deviceManager = new DeviceManagerService(
            new FakeUsbDeviceDetector(),
            new MobileDeviceClassifier(),
            settingsService,
            logger);

        var vm = new SettingsViewModel(settingsService, deviceManager, logger);

        // Non-existent path
        vm.AdbExecutablePath = Path.Combine(_tempDir, "adb.exe");
        vm.SaveSettingsCommand.Execute(null);
        Assert.True(vm.HasValidationError);
        Assert.Contains("not found", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);

        // Wrong executable name (existing file)
        var wrongExe = Path.Combine(_tempDir, "not_adb.exe");
        File.WriteAllText(wrongExe, "stub");
        vm.AdbExecutablePath = wrongExe;
        vm.SaveSettingsCommand.Execute(null);
        Assert.True(vm.HasValidationError);
        Assert.Contains("Expected 'adb.exe'", vm.StatusMessage);

        // Valid adb.exe
        var validAdb = Path.Combine(_tempDir, "adb.exe");
        File.WriteAllText(validAdb, "stub");
        vm.AdbExecutablePath = validAdb;
        vm.SaveSettingsCommand.Execute(null);
        Assert.False(vm.HasValidationError);
        Assert.Equal(validAdb, settingsService.Current.AdbExecutablePath);
    }
}
