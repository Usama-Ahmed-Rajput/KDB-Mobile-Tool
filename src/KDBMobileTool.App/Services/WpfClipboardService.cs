using System.Windows;
using KDBMobileTool.Core.Interfaces;

namespace KDBMobileTool.App.Services;

public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Clipboard.SetText(text);
        }
    }
}
