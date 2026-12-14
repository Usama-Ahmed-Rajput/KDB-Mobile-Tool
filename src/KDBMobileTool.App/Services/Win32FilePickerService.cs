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
            Filter = "Firmware & Archive Files (*.zip;*.tar;*.md5;*.bin;*.img;*.xml)|*.zip;*.tar;*.md5;*.bin;*.img;*.xml|All Files (*.*)|*.*",
            CheckFileExists = true
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }
}
