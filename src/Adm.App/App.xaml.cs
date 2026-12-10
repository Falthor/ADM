using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => WriteCrashLog(args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog(args.Exception);
            args.SetObserved();
        };
        // Closing the main window ends ADM, whatever other window is still open (detached
        // session, PVWA sign-in...).
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        ApplyLanguage();
        ApplyTheme();
        WindowBar.Register();
        Zoom.Register();
        base.OnStartup(e);
    }

    /// <summary>PVWA sign-out started when the main window closed; ADM waits for it a few seconds at most.</summary>
    internal static Task? PendingLogoff { get; set; }

    /// <summary>
    /// Ends the process for good: no ADM.exe may stay behind (an RDP control, a WebView2 or a
    /// pending task must not keep it alive without any window).
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            PendingLogoff?.Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            // Sign-out failed: the PVWA session expires by itself.
        }

        base.OnExit(e);
        Environment.Exit(e.ApplicationExitCode);
    }

    /// <summary>Loads the user's theme (dark by default) before the first window is created.</summary>
    private static void ApplyTheme()
    {
        var settings = new UserSettings();
        try
        {
            settings = new SettingsStore(AppPaths.SettingsFile).Load();
        }
        catch (Exception)
        {
            // Unreadable settings are reported by the main window; use the default theme.
        }

        ThemeManager.Apply(settings);
        Zoom.Apply(settings.Accessibility);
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

    /// <summary>
    /// Last errors that would close ADM, in %LOCALAPPDATA%\ADM\crash.log (type, message and stack
    /// only: never passwords or tokens), so a sudden close can be understood.
    /// </summary>
    internal static void WriteCrashLog(Exception? exception)
    {
        if (exception is null)
        {
            return;
        }

        try
        {
            var folder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM");
            System.IO.Directory.CreateDirectory(folder);
            var file = System.IO.Path.Combine(folder, "crash.log");
            if (System.IO.File.Exists(file) && new System.IO.FileInfo(file).Length > 512 * 1024)
            {
                System.IO.File.Delete(file);
            }

            System.IO.File.AppendAllText(file, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] {exception}{Environment.NewLine}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Nothing more can be done while crashing.
        }
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog(e.Exception);
        TopWindow.Show(e.Exception.Message, Loc.T("App_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;

        // Error while the main window was opening: nothing can be shown, so ADM closes instead
        // of staying in the background without any window.
        if (Current?.MainWindow is not { IsLoaded: true, IsVisible: true })
        {
            Current?.Shutdown(1);
        }
    }
}
