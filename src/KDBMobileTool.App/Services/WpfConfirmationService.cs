using System.Windows;
using KDBMobileTool.Core.Interfaces;

namespace KDBMobileTool.App.Services;

public sealed class WpfConfirmationService : IConfirmationService
{
    public bool Confirm(string title, string message)
    {
        var result = MessageBox.Show(
            message,
            title,
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);

        return result == MessageBoxResult.Yes;
    }
}
