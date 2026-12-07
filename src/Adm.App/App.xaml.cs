using System.Windows;
using System.Windows.Threading;

namespace Adm.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        base.OnStartup(e);
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "ADM - erreur", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
