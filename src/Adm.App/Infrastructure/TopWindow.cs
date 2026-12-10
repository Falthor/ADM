using System.Windows;

namespace Adm.App.Infrastructure;

/// <summary>
/// The ADM window on top: the main window, or the last dialog opened over it (Settings, then
/// Configurer…, then the KeePass list…). Messages are owned by it, so they stay in front and
/// block ADM until closed, even when KeePass had the focus.
/// </summary>
public static class TopWindow
{
    public static Window? Find()
    {
        var window = Application.Current?.MainWindow;
        while (window?.OwnedWindows.OfType<Window>().LastOrDefault(w => w.IsVisible) is { } child)
        {
            window = child;
        }

        return window;
    }

    /// <summary>ADM message (themed, see AdmMessageDialog) owned by the top ADM window, brought to the front first.</summary>
    public static MessageBoxResult Show(string message, string title, MessageBoxButton buttons, MessageBoxImage image)
    {
        var owner = Find();
        if (owner is null || !owner.IsVisible)
        {
            return Adm.App.Views.AdmMessageDialog.Show(null, message, title, buttons, image);
        }

        if (owner.WindowState == WindowState.Minimized)
        {
            owner.WindowState = WindowState.Normal;
        }

        owner.Activate();
        return Adm.App.Views.AdmMessageDialog.Show(owner, message, title, buttons, image);
    }
}
