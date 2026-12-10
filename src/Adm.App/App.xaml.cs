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
        StartJournal();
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

        Log($"Sortie normale d'ADM (code {e.ApplicationExitCode}).");
        try
        {
            System.IO.File.Delete(RunningMarker);
        }
        catch (Exception)
        {
            // Reported as an abrupt stop at the next start: harmless.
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

    private static readonly string LogFolder =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM");

    /// <summary>Present while ADM runs; still there at the next start = ADM stopped without closing.</summary>
    private static string RunningMarker => System.IO.Path.Combine(LogFolder, "running");

    /// <summary>
    /// Journal of %LOCALAPPDATA%\ADM\crash.log: errors that would close ADM, how ADM ended (normal
    /// exit, main window closed and by what, Windows session ending, abrupt stop found at the next
    /// start) and session ends. Never passwords or tokens.
    /// </summary>
    internal static void Log(string line)
    {
        try
        {
            System.IO.Directory.CreateDirectory(LogFolder);
            var file = System.IO.Path.Combine(LogFolder, "crash.log");
            if (System.IO.File.Exists(file) && new System.IO.FileInfo(file).Length > 512 * 1024)
            {
                System.IO.File.Delete(file);
            }

            System.IO.File.AppendAllText(file, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] {line}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // Nothing more can be done while crashing.
        }
    }

    /// <summary>Errors that would close ADM (type, message and stack).</summary>
    internal static void WriteCrashLog(Exception? exception)
    {
        if (exception is not null)
        {
            Log($"ERREUR {exception}{Environment.NewLine}");
        }
    }

    /// <summary>
    /// A native crash (RDP control, browser) ends the process without any .NET error: the marker
    /// left by the previous run tells it, and Windows' Event Viewer (Application log) has the
    /// faulting module.
    /// </summary>
    private void StartJournal()
    {
        if (System.IO.File.Exists(RunningMarker))
        {
            Log("ADM s'était arrêté brutalement à la dernière utilisation, sans erreur .NET (plantage natif probable : contrôle RDP ou navigateur). "
                + "Détail : Observateur d'événements > Journaux Windows > Application, erreur ADM.exe.");
        }

        Log($"Démarrage d'ADM {typeof(App).Assembly.GetName().Version} (processus {Environment.ProcessId}).");
        try
        {
            System.IO.Directory.CreateDirectory(LogFolder);
            System.IO.File.WriteAllText(RunningMarker, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception)
        {
            // No marker: an abrupt stop will just not be reported.
        }

        SessionEnding += (_, args) => Log($"Fin de la session Windows ({args.ReasonSessionEnding}) : ADM se ferme.");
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
