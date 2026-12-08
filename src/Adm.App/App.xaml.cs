using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Adm.Core.Localization;
using Adm.Core.Storage;

namespace Adm.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        ApplyLanguage();
        base.OnStartup(e);
    }

    /// <summary>Chooses the interface language before the first window is created.</summary>
    private static void ApplyLanguage()
    {
        string? user = null;
        string? itDefault = null;
        try
        {
            user = new SettingsStore(AppPaths.SettingsFile).Load().Language;
            itDefault = ItConfigStore.Load(AppPaths.ItConfigFile).DefaultLanguage;
        }
        catch (Exception)
        {
            // Unreadable files are reported later by the main window; the language falls back to Windows'.
        }

        var culture = Loc.Resolve(user, itDefault, CultureInfo.CurrentUICulture);
        Loc.Culture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, Loc.T("App_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
