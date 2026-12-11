using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Adm.App.ViewModels;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Adm.App.Views;

/// <summary>
/// Built-in browser of an HTML5 gateway session: posts PSMGWRequest to PSMGWURL once, like the
/// PVWA web page, and shows the session. Kept alive while the tab is open (tab contents are hidden,
/// not destroyed), so switching tabs does not reload the single-use request.
/// </summary>
public sealed class GatewayBrowser : Grid
{
    private readonly WebView2 _browser = new();
    private readonly Border _undockedCard = new() { Visibility = Visibility.Collapsed };
    private GatewayTabViewModel? _tab;
    private GatewayWindow? _window;
    private bool _started;

    public GatewayBrowser()
    {
        Children.Add(_browser);
        Children.Add(_undockedCard);
        BuildUndockedCard();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>"Cette session est ouverte dans sa propre fenêtre", with Rattacher and Afficher la fenêtre.</summary>
    private void BuildUndockedCard()
    {
        var text = new TextBlock { Text = Loc.T("Session_Undocked"), FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 12) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "TextSoft");
        var dock = new Button { Content = Loc.T("Menu_Dock"), Margin = new Thickness(0, 0, 8, 0) };
        dock.SetResourceReference(StyleProperty, "PrimaryButton");
        dock.Click += (_, _) => Dock(fromWindow: false);
        var show = new Button { Content = Loc.T("Session_ShowWindow") };
        show.SetResourceReference(StyleProperty, "DialogButton");
        show.Click += (_, _) => ShowWindow();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(dock);
        buttons.Children.Add(show);
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(text);
        panel.Children.Add(buttons);
        _undockedCard.Child = panel;
    }

    /// <summary>
    /// Moves the browser (the running session, not a new one) into its own window, same size as the
    /// tab so the remote screen keeps its size. "Rattacher" or closing the window puts it back.
    /// </summary>
    private void Undock()
    {
        if (_window is not null || _tab is null || _tab.IsClosed)
        {
            return;
        }

        var source = PresentationSource.FromVisual(this);
        var scale = source?.CompositionTarget?.TransformFromDevice ?? System.Windows.Media.Matrix.Identity;
        var topLeft = scale.Transform(PointToScreen(new Point(0, 0)));
        var width = Math.Max(640, ActualWidth);
        var height = Math.Max(420, ActualHeight);
        Children.Remove(_browser);
        var window = new GatewayWindow(_tab, _browser)
        {
            Left = topLeft.X + 40,
            Top = topLeft.Y,
            Width = width + GatewayWindow.Chrome.Width,
            Height = height + GatewayWindow.Chrome.Height,
        };
        window.DockClicked += (_, _) => Dock(fromWindow: false);
        window.Closing += (_, args) =>
        {
            if (IsPageClosing())
            {
                args.Cancel = true;
                return;
            }

            Dock(fromWindow: true);
        };
        if (Window.GetWindow(this) is { } main)
        {
            // ADM closes: the detached window goes with it.
            EventHandler onMainClosed = (_, _) => window.Close();
            main.Closed += onMainClosed;
            window.Closed += (_, _) => main.Closed -= onMainClosed;
        }

        _window = window;
        _tab.IsUndocked = true;
        _undockedCard.Visibility = Visibility.Visible;
        window.Show();
    }

    private void ShowWindow()
    {
        if (_window is not { } window)
        {
            return;
        }

        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    /// <summary>Puts the browser back into its tab (also when its window is closed).</summary>
    private void Dock(bool fromWindow)
    {
        if (_window is not { } window)
        {
            return;
        }

        _window = null;
        window.ReleaseBrowser();
        if (!Children.Contains(_browser))
        {
            Children.Insert(0, _browser);
        }

        if (!fromWindow)
        {
            window.Close();
        }

        _undockedCard.Visibility = Visibility.Collapsed;
        if (_tab is not null)
        {
            _tab.IsUndocked = false;
            if (!_tab.IsClosed && Window.GetWindow(this)?.DataContext is MainViewModel main)
            {
                main.SelectedTab = _tab;
            }
        }
    }

    /// <summary>
    /// The tab was closed: free the browser once WPF is done with it (never inside one of its own
    /// events, which brings the whole application down).
    /// </summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_tab is null || !_tab.IsClosed)
        {
            return;
        }

        // Closed while detached: its window closes, the browser comes back here to be freed.
        Dock(fromWindow: false);

        // Leave the gateway page first (ends its session cleanly), then free the browser a moment
        // later, outside any WebView2 or layout event.
        try
        {
            _browser.CoreWebView2?.Stop();
            _browser.CoreWebView2?.Navigate("about:blank");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
        {
            // Already gone with its process.
        }

        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                _browser.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
            {
                // Already gone with its process.
            }
        };
        timer.Start();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started || DataContext is not GatewayTabViewModel tab)
        {
            return;
        }

        _started = true;
        _tab = tab;
        tab.UndockRequested += (_, _) => Undock();
        tab.DockRequested += (_, _) => Dock(fromWindow: false);
        tab.ShowWindowRequested += (_, _) => ShowWindow();
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder);
            await _browser.EnsureCoreWebView2Async(environment);
            var core = _browser.CoreWebView2;
            DetachWindowCloseHandler(core);
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NavigationCompleted += OnNavigationCompleted;

            // Only the gateway's own https site (host and port of PSMGWURL) is shown in this tab:
            // a redirection elsewhere is stopped, so no other page gets the session or the clipboard.
            var gatewayUrl = tab.Gateway.Url;
            bool IsGateway(string? uri) => Adm.Core.Pvwa.PvwaClient.IsSameHttpsOrigin(gatewayUrl, uri);
            core.NavigationStarting += (_, args) =>
            {
                if (!IsGateway(args.Uri) && args.Uri != "about:blank")
                {
                    args.Cancel = true;
                    AdmLog.Warn(LogCategory.Security, $"Session HTML5 : navigation hors de la passerelle bloquée (vers {HostOf(args.Uri)}).", null, tab.LogEntryId, tab.SessionId);
                }
            };

            // The gateway may open a new window (e.g. on reconnect): kept in this tab, only for the gateway itself.
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                if (IsGateway(args.Uri))
                {
                    core.Navigate(args.Uri);
                }
                else
                {
                    AdmLog.Warn(LogCategory.Security, $"Session HTML5 : fenêtre hors de la passerelle bloquée (vers {HostOf(args.Uri)}).", null, tab.LogEntryId, tab.SessionId);
                }
            };

            // The gateway asks for the clipboard (copy/paste with the remote session): allowed without the
            // browser's "souhaite voir le Presse-papiers" prompt for the gateway only, refused for any other page.
            core.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
                {
                    args.State = IsGateway(args.Uri) ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
                    if (args.State == CoreWebView2PermissionState.Deny)
                    {
                        AdmLog.Warn(LogCategory.Security, $"Session HTML5 : accès au presse-papiers refusé à {HostOf(args.Uri)}.", null, tab.LogEntryId, tab.SessionId);
                    }

                    args.Handled = true;
                }
            };

            // Logoff in the remote Windows makes the gateway page close its window (window.close()):
            // the session is shown as ended and the tab stays until the user closes it.
            core.WindowCloseRequested += (_, _) =>
            {
                AdmLog.Info(LogCategory.Connection, "Session HTML5 terminée par la page (logoff).", tab.LogEntryId, tab.SessionId);
                Dispatcher.BeginInvoke(() => tab.MarkEnded());
            };
            core.ProcessFailed += (_, args) =>
            {
                AdmLog.Error(LogCategory.Connection, $"Navigateur de la session HTML5 en échec : {args.ProcessFailedKind} ({args.Reason}, code {args.ExitCode}).", null, tab.LogEntryId, tab.SessionId);
                Dispatcher.BeginInvoke(() => ShowError(Loc.F("Gateway_Failed", args.ProcessFailedKind.ToString())));
            };

            var body = "PSMGWRequest=" + Uri.EscapeDataString(tab.Gateway.Request);
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            var request = environment.CreateWebResourceRequest(tab.Gateway.Url, "POST", stream, "Content-Type: application/x-www-form-urlencoded");
            core.NavigateWithWebResourceRequest(request);
            AdmLog.Info(LogCategory.Connection, "Session HTML5 (passerelle PSM) lancée.", tab.LogEntryId, tab.SessionId);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            AdmLog.Error(LogCategory.Connection, "WebView2 (Edge) absent : session HTML5 impossible.", null, tab.LogEntryId, tab.SessionId);
            ShowError(Loc.T("Pvwa_NoWebView2"));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            AdmLog.Error(LogCategory.Connection, "Session HTML5 impossible à démarrer.", ex, tab.LogEntryId, tab.SessionId);
            ShowError(Loc.F("Gateway_Failed", ex.Message));
        }
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_tab is null)
        {
            return;
        }

        if (e.IsSuccess)
        {
            _tab.IsError = false;
            _tab.Status = string.Empty;
        }
        else
        {
            AdmLog.Error(LogCategory.Connection, $"Passerelle HTML5 en erreur : {e.WebErrorStatus} (HTTP {e.HttpStatusCode}).", null, _tab.LogEntryId, _tab.SessionId);
            ShowError(Loc.F("Gateway_Failed", e.WebErrorStatus.ToString()));
        }
    }

    /// <summary>
    /// The WPF WebView2 control closes the window that holds it when the page calls
    /// window.close(), which the gateway does at Windows logoff: that window was ADM's main
    /// window, so ADM ended (crash.log, 2026-12-10). Its own handler is taken off; the tab shows
    /// the end of the session instead (see <see cref="IsPageClosing"/> for the safety net).
    /// </summary>
    private void DetachWindowCloseHandler(CoreWebView2 core)
    {
        for (var type = _browser.GetType(); type is not null; type = type.BaseType)
        {
            var method = type.GetMethod(PageCloseHandler, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly);
            if (method is null)
            {
                continue;
            }

            try
            {
                core.WindowCloseRequested -= (EventHandler<object>)Delegate.CreateDelegate(typeof(EventHandler<object>), _browser, method);
                return;
            }
            catch (ArgumentException)
            {
                break;
            }
        }

        AdmLog.Warn(LogCategory.App, "WebView2 : gestionnaire de fermeture du contrôle introuvable, la fermeture de fenêtre sera annulée à la place.");
    }

    /// <summary>Name of the WebView2 control's own handler that closes its window.</summary>
    private const string PageCloseHandler = "CoreWebView2_WindowCloseRequested";

    /// <summary>
    /// True while a window is being closed by a page (window.close() through the WebView2
    /// control): ADM's windows refuse that close.
    /// </summary>
    internal static bool IsPageClosing() =>
        new System.Diagnostics.StackTrace(false).GetFrames().Any(f => f.GetMethod()?.Name == PageCloseHandler);

    private static string HostOf(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ? parsed.Scheme + "://" + parsed.Host : "?";

    private void ShowError(string message)
    {
        if (_tab is not null)
        {
            _tab.IsError = true;
            _tab.Status = message;
        }
    }
}
