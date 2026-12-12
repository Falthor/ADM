using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        ScreenshotRunner.Parse(e.Args);
        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            WriteCrashLog(args.ExceptionObject as Exception, "erreur non gérée (processus)");
            AdmLog.Flush();
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteCrashLog(args.Exception, "erreur d'une tâche en arrière-plan");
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
        catch (Exception ex)
        {
            // Sign-out failed: the PVWA session expires by itself.
            AdmLog.Debug(LogCategory.Pvwa, "Déconnexion du PVWA à la fermeture en échec (la session expirera seule).", ex);
        }

        Log($"Sortie normale d'ADM (code {e.ApplicationExitCode}).");
        AdmLog.Flush();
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

    /// <summary>A line of category App in the journal (start, exit, Windows session end). Never passwords or tokens.</summary>
    internal static void Log(string line) => AdmLog.Info(LogCategory.App, line);

    /// <summary>Errors that would close ADM: type, message and full stack.</summary>
    internal static void WriteCrashLog(Exception? exception, string origin = "erreur non gérée")
    {
        if (exception is not null)
        {
            AdmLog.Error(LogCategory.App, $"Plantage évité ou fatal ({origin}) : {exception.GetType().Name}: {exception.Message}", exception);
        }
    }

    /// <summary>
    /// Starts the journal (level and retention from the user and IT settings). A native crash (RDP
    /// control, browser) ends the process without any .NET error: the marker left by the previous run
    /// tells it, and Windows' Event Viewer (Application log) has the faulting module.
    /// </summary>
    private void StartJournal()
    {
        try
        {
            var it = ItConfigStore.Load(AppPaths.ItConfigFile);
            var settings = new SettingsStore(AppPaths.SettingsFile).Load();
            AdmLog.Configure(settings.EffectiveLogLevel(it), it.LogRetentionDays);
        }
        catch (Exception ex)
        {
            AdmLog.Configure(AdmLogLevel.Info, AdmLog.DefaultRetentionDays);
            AdmLog.Warn(LogCategory.Config, "Paramètres ou configuration IT illisibles au démarrage : journal au niveau Info.", ex);
        }

        if (System.IO.File.Exists(RunningMarker))
        {
            AdmLog.Warn(LogCategory.App, "ADM s'était arrêté brutalement à la dernière utilisation, sans erreur .NET (plantage natif probable : contrôle RDP ou navigateur). "
                + "Détail : Observateur d'événements > Journaux Windows > Application, erreur ADM.exe.");
        }

        Log($"Démarrage d'ADM {AppInfo.Version} ({AppInfo.Channel}), processus {Environment.ProcessId}, journal {AdmLog.LevelText(AdmLog.MinLevel)}.");
        try
        {
            System.IO.Directory.CreateDirectory(LogFolder);
            System.IO.File.WriteAllText(RunningMarker, Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception ex)
        {
            // No marker: an abrupt stop will just not be reported.
            AdmLog.Warn(LogCategory.App, "Marqueur de fonctionnement non écrit : un arrêt brutal ne sera pas signalé au prochain démarrage.", ex);
        }

        SessionEnding += (_, args) =>
        {
            Log($"Fin de la session Windows ({args.ReasonSessionEnding}) : ADM se ferme.");
            AdmLog.Flush();
        };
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
