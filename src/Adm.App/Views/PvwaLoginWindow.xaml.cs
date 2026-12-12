using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Pvwa;
using Microsoft.Web.WebView2.Core;

namespace Adm.App.Views;

/// <summary>
/// "Connexion au PVWA": built-in browser on the PVWA SAML page, which sends the user to PingID
/// (another URL), then back to the PVWA with a SAMLResponse. ADM catches that answer before the
/// PVWA web page uses it and exchanges it for an API token (memory only). ADM never sees the
/// user's password: it is typed in the PingID / identity provider pages.
/// </summary>
public partial class PvwaLoginWindow : Window
{
    private readonly string _base;
    private readonly string _startUrl;
    private readonly bool _samlApiLogon;
    private readonly string _pvwaHost;
    private CoreWebView2Environment? _environment;
    private bool _captured;
    private bool _leftPvwa;

    /// <param name="startUrl">IdP-initiated sign-in page; empty = the PVWA SAML page.</param>
    /// <param name="samlApiLogon">
    /// True: catch the SAMLResponse and open an API session with it (/API/auth/SAML/Logon).
    /// False (default): let the PVWA web sign-in finish, then take the session token the PVWA
    /// web page sends with its own API calls (the PVWA refused the SAML answer to its own request).
    /// </param>
    public PvwaLoginWindow(string pvwaUrl, string startUrl, bool samlApiLogon)
    {
        InitializeComponent();
        _samlApiLogon = samlApiLogon;
        _base = PvwaClient.Normalize(pvwaUrl);
        _startUrl = string.IsNullOrWhiteSpace(startUrl) ? PvwaClient.SamlStartUrl(_base) : startUrl.Trim();
        _pvwaHost = Uri.TryCreate(_base, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
        ShowStep(0);
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) => Browser.Dispose();
    }

    /// <summary>API session token once signed in; null when cancelled.</summary>
    public string? Token { get; private set; }

    /// <summary>PVWA cookies of the built-in browser, sent with the API calls ("name=value; ...").</summary>
    public string Cookies { get; private set; } = string.Empty;

    /// <summary>Other headers the PVWA web page sends with its API calls (X-...), replayed by ADM.</summary>
    public IReadOnlyDictionary<string, string> Headers { get; private set; } = new Dictionary<string, string>();

    private async Task StartAsync()
    {
        try
        {
            // Own profile folder: cookies of the identity provider stay between sign-ins, nothing else.
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "WebView2");
            _environment = await CoreWebView2Environment.CreateAsync(null, folder);
            await Browser.EnsureCoreWebView2Async(_environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            AdmLog.Error(LogCategory.Pvwa, "WebView2 (Edge) absent : connexion PVWA impossible.");
            ShowError(Loc.T("Pvwa_NoWebView2"), retry: false);
            return;
        }
        catch (Exception ex)
        {
            AdmLog.Error(LogCategory.Pvwa, "Navigateur intégré (WebView2) impossible à démarrer.", ex);
            ShowError(Loc.F("Pvwa_BrowserError", ex.Message), retry: false);
            return;
        }

        var core = Browser.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.SourceChanged += (_, _) => ShowAddress(core.Source);
        core.NavigationStarting += (_, e) => OnNavigating(e.Uri);
        core.NavigationCompleted += (_, e) =>
        {
            if (!e.IsSuccess && !_captured && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                AdmLog.Error(LogCategory.Pvwa, $"Page de connexion PVWA en erreur : {e.WebErrorStatus} (HTTP {e.HttpStatusCode}).");
                ShowError(Loc.F("Pvwa_PageError", e.WebErrorStatus), retry: true);
            }
        };

        // Pop-ups (PingID "use another method"...) open in the same window.
        core.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            core.Navigate(e.Uri);
        };
        core.WebMessageReceived += OnWebMessage;
        if (_samlApiLogon)
        {
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Document);
            core.WebResourceRequested += OnWebResourceRequested;
            await core.AddScriptToExecuteOnDocumentCreatedAsync(CaptureScript(_pvwaHost));
        }
        else
        {
            core.WebResourceResponseReceived += OnWebApiResponse;
        }

        Navigate();
    }

    private void Navigate()
    {
        ErrorBand.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        BusyPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        _captured = false;
        _leftPvwa = false;
        ShowStep(0);
        Browser.CoreWebView2?.Navigate(_startUrl);
    }

    private void OnRetry(object sender, RoutedEventArgs e) => Navigate();

    /// <summary>
    /// Script run in every page: when the identity provider's page posts the SAMLResponse to the
    /// PVWA, hand it to ADM instead (the PVWA would otherwise use it for its web session, and
    /// a SAML answer works only once).
    /// </summary>
    private static string CaptureScript(string pvwaHost) => """
        (function () {
          var pvwa = __HOST__.toLowerCase();
          function samlInput(form) { return form && form.querySelector ? form.querySelector('input[name="SAMLResponse"]') : null; }
          function forPvwa(form) {
            try { return new URL(form.getAttribute('action') || location.href, location.href).hostname.toLowerCase() === pvwa; }
            catch (e) { return false; }
          }
          function grab(form) {
            var input = samlInput(form);
            if (!input || !input.value || !forPvwa(form)) { return false; }
            window.chrome.webview.postMessage(JSON.stringify({ saml: input.value }));
            return true;
          }
          var submit = HTMLFormElement.prototype.submit;
          HTMLFormElement.prototype.submit = function () {
            if (grab(this)) { return; }
            return submit.apply(this, arguments);
          };
          document.addEventListener('submit', function (e) { if (grab(e.target)) { e.preventDefault(); } }, true);
          document.addEventListener('DOMContentLoaded', function () {
            var forms = document.forms;
            for (var i = 0; i < forms.length; i++) { if (grab(forms[i])) { return; } }
          });
        })();
        """.Replace("__HOST__", JsonSerializer.Serialize(pvwaHost), StringComparison.Ordinal);

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var json = JsonDocument.Parse(e.TryGetWebMessageAsString());
            if (json.RootElement.TryGetProperty("saml", out var saml) && saml.GetString() is { Length: > 0 } value)
            {
                _ = LogonAsync(value);
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            // Not ours.
        }
    }

    /// <summary>Backup when the script did not run: the POST of the SAMLResponse to the PVWA is answered by ADM.</summary>
    private void OnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        if (_captured || _environment is null || !string.Equals(e.Request.Method, "POST", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || !string.Equals(uri.Host, _pvwaHost, StringComparison.OrdinalIgnoreCase)
            || e.Request.Content is not { } content)
        {
            return;
        }

        string body;
        using (var reader = new StreamReader(content, Encoding.UTF8))
        {
            body = reader.ReadToEnd();
        }

        var saml = FormValue(body, "SAMLResponse");
        if (saml.Length == 0)
        {
            return;
        }

        var html = new MemoryStream(Encoding.UTF8.GetBytes("<html><body style=\"font-family:Segoe UI;color:#555\"></body></html>"));
        e.Response = _environment.CreateWebResourceResponse(html, 200, "OK", "Content-Type: text/html; charset=utf-8");
        _ = LogonAsync(saml);
    }

    /// <summary>
    /// Web sign-in: once the PVWA page is signed in, it calls its own REST API. ADM looks at
    /// those calls that succeed, takes what they carry (session token in Authorization or
    /// X-... headers, PVWA cookies), checks that the same session works from ADM, then closes.
    /// </summary>
    private void OnWebApiResponse(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
    {
        if (_captured || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri)
            || !string.Equals(uri.Host, _pvwaHost, StringComparison.OrdinalIgnoreCase)
            || uri.AbsolutePath.IndexOf("/api/", StringComparison.OrdinalIgnoreCase) < 0)
        {
            return;
        }

        // Diagnostic (names and statuses only, never values).
        _apiSeen++;
        _apiStatuses.Add(e.Response.StatusCode);
        foreach (var header in e.Request.Headers)
        {
            _headerNames.Add(header.Key);
        }

        if (_checking || e.Response.StatusCode != 200)
        {
            return;
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var header in e.Request.Headers)
        {
            var name = header.Key;
            var value = header.Value?.Trim() ?? string.Empty;
            if (value.Length == 0 || value.Equals("null", StringComparison.OrdinalIgnoreCase) || value.Equals("undefined", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Session of the web page: token headers (Authorization, X-CA66666...), its cookies,
            // and what the PVWA may compare them with (Origin, Referer, User-Agent).
            if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Cookie", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Origin", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Referer", StringComparison.OrdinalIgnoreCase)
                || name.Equals("User-Agent", StringComparison.OrdinalIgnoreCase)
                || (name.StartsWith("X-", StringComparison.OrdinalIgnoreCase) && !name.Equals("X-Requested-With", StringComparison.OrdinalIgnoreCase)))
            {
                headers[name] = value;
            }
        }

        _ = TryWebSessionAsync(headers);
    }

    private bool _checking;
    private int _apiSeen;
    private readonly HashSet<int> _apiStatuses = new();
    private readonly HashSet<string> _headerNames = new(StringComparer.OrdinalIgnoreCase);
    private string _lastCheck = "-";
    private DispatcherTimer? _diagnostic;

    /// <summary>Back on the PVWA after the identity provider: if no session is found after 20 s, say what ADM saw.</summary>
    private void StartDiagnostic()
    {
        if (_samlApiLogon || _diagnostic is not null)
        {
            return;
        }

        _diagnostic = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _diagnostic.Tick += (_, _) =>
        {
            _diagnostic.Stop();
            if (!_captured)
            {
                ErrorText.Text = Loc.F(
                    "Pvwa_NotDetected",
                    _apiSeen,
                    _apiStatuses.Count == 0 ? "-" : string.Join(", ", _apiStatuses.Order()),
                    _headerNames.Count == 0 ? "-" : string.Join(", ", _headerNames.Order()),
                    _lastCheck);
                ErrorBand.Visibility = Visibility.Visible;
            }
        };
        _diagnostic.Start();
    }

    /// <summary>Checks the web session from ADM (accounts list); keeps waiting when it is not signed in yet.</summary>
    private async Task TryWebSessionAsync(Dictionary<string, string> headers)
    {
        _checking = true;
        try
        {
            // The Cookie header the page really sent; else the browser's PVWA cookies.
            if (!headers.Remove("Cookie", out var cookies) || cookies.Length == 0)
            {
                cookies = await PvwaCookiesAsync();
            }

            headers.Remove("Authorization", out var token);
            using var client = new PvwaClient(_base, token ?? string.Empty, cookies: cookies, headers: headers);
            var status = await client.CheckSessionAsync();
            _lastCheck = $"{status} ({string.Join(", ", headers.Keys.Prepend(token is null ? "-" : "Authorization"))}, cookies {cookies.Split(';', StringSplitOptions.RemoveEmptyEntries).Length})";
            if (status is < 200 or >= 300)
            {
                return;
            }

            _captured = true;
            Token = token ?? string.Empty;
            Cookies = cookies;
            Headers = headers;
            ShowStep(2);
            Browser.Visibility = Visibility.Collapsed;
            BusyText.Text = Loc.T("Pvwa_SignedIn");
            BusyPanel.Visibility = Visibility.Visible;
            await Task.Delay(500);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or PvwaException)
        {
            // Not usable yet: wait for the next call of the page.
        }
        finally
        {
            _checking = false;
        }
    }

    private static string FormValue(string body, string name)
    {
        foreach (var pair in body.Split('&'))
        {
            var equal = pair.IndexOf('=');
            if (equal > 0 && Uri.UnescapeDataString(pair[..equal].Replace('+', ' ')) == name)
            {
                return Uri.UnescapeDataString(pair[(equal + 1)..].Replace('+', ' '));
            }
        }

        return string.Empty;
    }

    private async Task LogonAsync(string samlResponse)
    {
        if (_captured)
        {
            return;
        }

        _captured = true;
        ShowStep(1);
        Browser.Visibility = Visibility.Collapsed;
        BusyText.Text = Loc.T("Pvwa_OpeningSession");
        BusyPanel.Visibility = Visibility.Visible;
        try
        {
            Cookies = await PvwaCookiesAsync();
            Token = await PvwaClient.LogonWithSamlAsync(_base, samlResponse, cookies: Cookies);
            ShowStep(2);
            BusyText.Text = Loc.T("Pvwa_SignedIn");
            await Task.Delay(500);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is PvwaException or HttpRequestException or TaskCanceledException)
        {
            BusyPanel.Visibility = Visibility.Collapsed;
            AdmLog.Error(LogCategory.Pvwa, "Ouverture de session PVWA (SAML) refusée.", ex);
            ShowError(ex.Message, retry: true);
        }
    }

    /// <summary>Cookies of the PVWA site in the built-in browser (its session that sent the SAML request).</summary>
    private async Task<string> PvwaCookiesAsync()
    {
        if (Browser.CoreWebView2 is not { } core)
        {
            return string.Empty;
        }

        // With the trailing slash: cookies set for the path "/PasswordVault/" do not match "/PasswordVault".
        var cookies = await core.CookieManager.GetCookiesAsync(_base + "/API/");
        return string.Join("; ", cookies.Select(c => $"{c.Name}={c.Value}"));
    }

    private void OnNavigating(string url)
    {
        ShowAddress(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || _captured)
        {
            return;
        }

        var onPvwa = string.Equals(uri.Host, _pvwaHost, StringComparison.OrdinalIgnoreCase);
        if (!onPvwa)
        {
            _leftPvwa = true;
        }

        ShowStep(onPvwa && _leftPvwa ? 1 : 0);
        if (onPvwa && _leftPvwa)
        {
            StartDiagnostic();
        }
    }

    private void ShowAddress(string url)
    {
        AddressText.Text = url;
        var https = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        LockGlyph.Text = https ? "" : "";
        var lockBrush = "Danger";
        if (https)
        {
            lockBrush = "Success";
        }

        LockGlyph.SetResourceReference(TextBlock.ForegroundProperty, lockBrush);
        var onPvwa = Uri.TryCreate(url, UriKind.Absolute, out var uri) && string.Equals(uri.Host, _pvwaHost, StringComparison.OrdinalIgnoreCase);
        PageHint.Text = Loc.T(onPvwa ? "Pvwa_HintPvwa" : "Pvwa_HintIdp");
    }

    private void ShowError(string message, bool retry)
    {
        ErrorText.Text = message;
        ErrorBand.Visibility = Visibility.Visible;
        RetryButton.Visibility = retry ? Visibility.Visible : Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
    }

    /// <summary>Stepper "1 PingID — 2 PVWA — 3 Connecté": done, current, to do.</summary>
    private void ShowStep(int current)
    {
        StepsPanel.Children.Clear();
        var names = new[] { Loc.T("Pvwa_StepIdp"), Loc.T("Pvwa_StepPvwa"), Loc.T("Pvwa_StepDone") };
        for (var i = 0; i < names.Length; i++)
        {
            if (i > 0)
            {
                StepsPanel.Children.Add(new Border { Width = 30, Height = 1, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Background = Res("CardBorder") });
            }

            var done = i < current || (current == names.Length - 1 && i == current);
            var now = i == current && !done;
            var circle = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 8, 0),
                Background = done ? Res("Success") : now ? Res("Accent") : Brushes.Transparent,
                BorderBrush = done || now ? Brushes.Transparent : Res("TextFaint"),
                BorderThickness = new Thickness(1.5),
                Child = new TextBlock
                {
                    Text = done ? "✓" : (i + 1).ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = done || now ? Res("AccentFg") : Res("TextMuted"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            var label = new TextBlock
            {
                Text = names[i],
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = now ? Res("Text") : Res("TextSoft"),
            };
            var item = new StackPanel { Orientation = Orientation.Horizontal };
            item.Children.Add(circle);
            item.Children.Add(label);
            StepsPanel.Children.Add(item);
        }
    }

    private Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;
}
