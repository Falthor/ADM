using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Adm.App.ViewModels;
using Adm.Core.Localization;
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
    private GatewayTabViewModel? _tab;
    private bool _started;

    public GatewayBrowser()
    {
        Children.Add(_browser);
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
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
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder);
            await _browser.EnsureCoreWebView2Async(environment);
            var core = _browser.CoreWebView2;
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            core.NavigationCompleted += OnNavigationCompleted;

            // The gateway may open a new window (e.g. on reconnect): keep it in this tab.
            core.NewWindowRequested += (_, args) =>
            {
                args.Handled = true;
                core.Navigate(args.Uri);
            };
            // The gateway asks for the clipboard (copy/paste with the remote session): always allowed,
            // so the browser never shows its "souhaite voir le Presse-papiers" prompt.
            core.PermissionRequested += (_, args) =>
            {
                if (args.PermissionKind == CoreWebView2PermissionKind.ClipboardRead)
                {
                    args.State = CoreWebView2PermissionState.Allow;
                    args.Handled = true;
                }
            };

            // Logoff in the remote Windows makes the gateway page close its window. Closing the tab
            // from there brought ADM down: the session is shown as ended and the tab stays until the
            // user closes it.
            core.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(() => tab.MarkEnded());
            core.ProcessFailed += (_, args) => Dispatcher.BeginInvoke(() => ShowError(Loc.F("Gateway_Failed", args.ProcessFailedKind.ToString())));

            var body = "PSMGWRequest=" + Uri.EscapeDataString(tab.Gateway.Request);
            var stream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            var request = environment.CreateWebResourceRequest(tab.Gateway.Url, "POST", stream, "Content-Type: application/x-www-form-urlencoded");
            core.NavigateWithWebResourceRequest(request);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowError(Loc.T("Pvwa_NoWebView2"));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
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
            ShowError(Loc.F("Gateway_Failed", e.WebErrorStatus.ToString()));
        }
    }

    private void ShowError(string message)
    {
        if (_tab is not null)
        {
            _tab.IsError = true;
            _tab.Status = message;
        }
    }
}
