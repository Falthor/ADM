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

        Dispatcher.BeginInvoke(() =>
        {
            try
            {
                _browser.Dispose();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException or ObjectDisposedException)
            {
                // Already gone with its process.
            }
        }, System.Windows.Threading.DispatcherPriority.Background);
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
            // Logoff in the gateway page closes its window: close the tab, but only after this event
            // returns (closing the tab frees the browser that raises it).
            core.WindowCloseRequested += (_, _) => Dispatcher.BeginInvoke(() => tab.CloseCommand.Execute(null));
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
