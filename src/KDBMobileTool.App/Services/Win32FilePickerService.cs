using KDBMobileTool.Core.ViewModels;
using Microsoft.Win32;

namespace KDBMobileTool.App.Services;

public sealed class Win32FilePickerService : IFilePickerService
{
    public string? PickFirmwareFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Firmware / Package File (Preparation Only)",
            Filter = "Firmware & Archive Files (*.zip;*.tar;*.md5;*.bin;*.img;*.xml;*.txt)|*.zip;*.tar;*.md5;*.bin;*.img;*.xml;*.txt|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickExecutableFile(string title, string expectedFileName)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = $"{expectedFileName} ({expectedFileName})|{expectedFileName}|Executable Files (*.exe)|*.exe|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickSaveReportFile(string defaultFileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Diagnostic Report",
            FileName = defaultFileName,
            Filter = "Markdown Report (*.md)|*.md|JSON Report (*.json)|*.json|Text Report (*.txt)|*.txt|All Files (*.*)|*.*",
            DefaultExt = ".md"
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
