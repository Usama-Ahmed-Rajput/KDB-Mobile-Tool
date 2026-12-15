using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Tests.Fakes;

internal sealed class FakeDispatcherService : IDispatcherService
{
    public void Invoke(Action action) => action();
}

internal sealed class FakeSettingsService : ISettingsService
{
    public AppSettings Current { get; } = new()
    {
        ProductName = "KDB MOBILE TOOL",
        BrandName = "KDB",
        Version = "1.0.2",
        LogDirectory = Path.GetTempPath()
    };

    public string SettingsFilePath => Path.Combine(Path.GetTempPath(), "fake-settings.json");
    public bool TrySave(out string? errorMessage)
    {
        errorMessage = null;
        return true;
    }
    public void Reload() { }
}

internal sealed class FakeAdbService : IAdbService
{
    public Task<ProtocolStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ProtocolStatusInfo("ADB", "Not Installed", "Fake ADB", false));

    public PlatformToolLocation LocateExecutable() =>
        new(false, null, "Not configured");

    public Task<AdbVersionInfo> GetVersionAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdbVersionInfo(false, null, "Not configured", "Unavailable", "Not installed"));

    public Task<AdbOperationResult> StartServerAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdbOperationResult(false, "Not installed", Array.Empty<AdbDeviceInfo>()));

    public Task<AdbOperationResult> StopServerAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdbOperationResult(false, "Not installed", Array.Empty<AdbDeviceInfo>()));

    public Task<AdbOperationResult> EnumerateDevicesAsync(bool fetchProperties = true, CancellationToken cancellationToken = default) =>
        Task.FromResult(new AdbOperationResult(false, "Not installed", Array.Empty<AdbDeviceInfo>()));
}

internal sealed class FakeUsbDeviceDetector : IUsbDeviceDetector
{
    public event EventHandler<UsbDeviceInfo>? DeviceArrived;
    public event EventHandler<string>? DeviceRemoved;
    public event EventHandler<string>? DetectionError;

    public Func<bool, CancellationToken, Task<IReadOnlyList<UsbDeviceInfo>>>? EnumerateHandler { get; set; }
    public bool IsMonitoring { get; private set; }

    public Task<IReadOnlyList<UsbDeviceInfo>> EnumerateDevicesAsync(
        bool includeGenericHubs,
        CancellationToken cancellationToken = default)
    {
        if (EnumerateHandler is not null)
        {
            return EnumerateHandler(includeGenericHubs, cancellationToken);
        }

        return Task.FromResult<IReadOnlyList<UsbDeviceInfo>>(Array.Empty<UsbDeviceInfo>());
    }

    public void StartMonitoring() => IsMonitoring = true;
    public void StopMonitoring() => IsMonitoring = false;

    public void SimulateArrival(UsbDeviceInfo device) => DeviceArrived?.Invoke(this, device);
    public void SimulateRemoval(string deviceId) => DeviceRemoved?.Invoke(this, deviceId);
    public void SimulateError(string message) => DetectionError?.Invoke(this, message);

    public void Dispose() => StopMonitoring();
}
