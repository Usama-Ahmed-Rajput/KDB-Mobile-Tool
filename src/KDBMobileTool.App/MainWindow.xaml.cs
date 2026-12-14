using System.Windows;
using KDBMobileTool.Core.Services;
using KDBMobileTool.Core.ViewModels;

namespace KDBMobileTool.App;

public partial class MainWindow : Window, IAppWindowHost
{
    private readonly MainViewModel _viewModel;
    private readonly WindowStateCoordinator _windowCoordinator;
    private bool _initialized;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _windowCoordinator = new WindowStateCoordinator(this);
        DataContext = _viewModel;
        Loaded += OnLoaded;
    }

    public AppWindowState CurrentState
    {
        get => WindowState switch
        {
            WindowState.Minimized => AppWindowState.Minimized,
            WindowState.Maximized => AppWindowState.Maximized,
            _ => AppWindowState.Normal
        };
        set => WindowState = value switch
        {
            AppWindowState.Minimized => WindowState.Minimized,
            AppWindowState.Maximized => WindowState.Maximized,
            _ => WindowState.Normal
        };
    }

    public void CloseWindow() => Close();

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (OperationCanceledException)
        {
            // Ignore cancellation on window close.
        }
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        _windowCoordinator.Minimize();

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        _windowCoordinator.ToggleMaximizeRestore();

    private void OnCloseClick(object sender, RoutedEventArgs e) =>
        _windowCoordinator.Close();
}
