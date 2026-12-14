namespace KDBMobileTool.Core.Services;

public enum AppWindowState
{
    Normal,
    Minimized,
    Maximized
}

public interface IAppWindowHost
{
    AppWindowState CurrentState { get; set; }
    void CloseWindow();
}

/// <summary>
/// Testable coordinator for custom title-bar window state transitions (Minimize, Maximize/Restore, Close).
/// </summary>
public sealed class WindowStateCoordinator
{
    private readonly IAppWindowHost _host;

    public WindowStateCoordinator(IAppWindowHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    public void Minimize() => _host.CurrentState = AppWindowState.Minimized;

    public void ToggleMaximizeRestore() =>
        _host.CurrentState = _host.CurrentState == AppWindowState.Maximized
            ? AppWindowState.Normal
            : AppWindowState.Maximized;

    public void Close() => _host.CloseWindow();
}
