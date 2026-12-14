using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using KDBMobileTool.Core.Interfaces;
using KDBMobileTool.Core.Models;

namespace KDBMobileTool.Core.ViewModels;

public sealed partial class LogsViewModel : ObservableObject, IDisposable
{
    private readonly IAppLogger _logger;
    private readonly IDispatcherService _dispatcher;
    private bool _disposed;

    [ObservableProperty]
    private string _selectedLevelFilter = "All";

    public LogsViewModel(IAppLogger logger, IDispatcherService dispatcher)
    {
        _logger = logger;
        _dispatcher = dispatcher;
        LogFilePath = logger.CurrentLogFilePath;

        _logger.EntryLogged += OnEntryLogged;
        LoadEntries();
    }

    public ObservableCollection<LogEntry> Entries { get; } = [];

    public IReadOnlyList<string> LevelFilterOptions { get; } =
        ["All", "Info", "Warning", "Error", "Debug"];

    public string LogFilePath { get; }

    partial void OnSelectedLevelFilterChanged(string value) => LoadEntries();

    [RelayCommand]
    private void Refresh() => LoadEntries();

    [RelayCommand]
    private void ClearDisplay()
    {
        _logger.ClearInMemoryEntries();
        Entries.Clear();
    }

    private void OnEntryLogged(object? sender, LogEntry entry) =>
        _dispatcher.Invoke(LoadEntries);

    private void LoadEntries()
    {
        var entries = _logger.GetRecentEntries(300);
        Entries.Clear();

        foreach (var entry in entries)
        {
            if (SelectedLevelFilter != "All" &&
                !entry.Level.ToString().Equals(SelectedLevelFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            Entries.Add(entry);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _logger.EntryLogged -= OnEntryLogged;
    }
}
