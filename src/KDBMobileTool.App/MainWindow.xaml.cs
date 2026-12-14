using System.Windows;
using KDBMobileTool.Core.ViewModels;

namespace KDBMobileTool.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private bool _initialized;

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = _viewModel;
        Loaded += OnLoaded;
    }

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
}
