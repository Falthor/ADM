using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.Core.Keeper;
using Adm.Core.Localization;
using Adm.Core.Logging;
using KeeperSecurity.Authentication;
using KeeperSecurity.Authentication.Sync;
using Microsoft.Web.WebView2.Core;

namespace Adm.App.Views;

/// <summary>
/// "Connexion à Keeper": Keeper sends ADM to the company's SSO (OneLogin, PingID...) in the built-in
/// browser. At the end, Keeper's page holds a token that ADM takes and gives back to Keeper.
/// The first time on a computer, Keeper asks to approve the device (Keeper Automator, a push, or an
/// admin). Then the vault is read in memory. ADM never sees the user's password.
/// </summary>
public partial class KeeperLoginWindow : Window
{
    private readonly KeeperClient _client;
    private readonly string _email;
    private readonly DispatcherTimer _approvalTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private SsoTokenStep? _ssoStep;
    private AuthStep? _shownStep;
    private bool _browserReady;
    private bool _tokenSent;
    private bool _adminAsked;
    private bool _done;

    public KeeperLoginWindow(KeeperClient client, string email)
    {
        InitializeComponent();
        _client = client;
        _email = email;
        AccountText.Text = $"{email} · {client.Server}";
        ShowStep(0);
        _client.StepChanged += OnStepChanged;
        _approvalTimer.Tick += async (_, _) => await ResumeApprovalAsync();
        Loaded += async (_, _) => await StartAsync();
        Closed += (_, _) =>
        {
            _approvalTimer.Stop();
            _client.StepChanged -= OnStepChanged;
            if (!_done)
            {
                _client.Cancel();
            }

            Browser.Dispose();
        };
    }

    private async Task StartAsync()
    {
        ErrorBand.Visibility = Visibility.Collapsed;
        RetryButton.Visibility = Visibility.Collapsed;
        _tokenSent = false;
        _adminAsked = false;
        ShowBusy(Loc.T("Keeper_Starting"));
        try
        {
            await _client.StartAsync(_email);
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            AdmLog.Error(LogCategory.Keeper, "Démarrage de la connexion Keeper en échec.", ex);
            ShowError(Loc.F("Keeper_Error", ex.Message));
            return;
        }

        // The step may already be there (the SDK raises its event on a worker thread).
        await OnStepAsync();
    }

    private void OnRetry(object sender, RoutedEventArgs e) => _ = StartAsync();

    private void OnStepChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(async () => await OnStepAsync());

    /// <summary>Shows what the current sign-in step needs.</summary>
    private async Task OnStepAsync()
    {
        var step = _client.Auth.Step;
        if (ReferenceEquals(step, _shownStep) || _done)
        {
            return;
        }

        _shownStep = step;
        _approvalTimer.Stop();
        switch (step)
        {
            case SsoTokenStep sso:
                await ShowSsoAsync(sso);
                break;
            case SsoDataKeyStep:
            case DeviceApprovalStep:
                ShowApproval();
                break;
            case ConnectedStep:
                await OpenVaultAsync();
                break;
            case ErrorStep error:
                AdmLog.Error(LogCategory.Keeper, $"Connexion Keeper refusée : code {error.Code}.");
                ShowError(Loc.F("Keeper_Error", string.IsNullOrEmpty(error.Message) ? error.Code : error.Message));
                break;
            case PasswordStep:
                AdmLog.Error(LogCategory.Keeper, "Keeper demande un mot de passe maître (SSO attendu).");
                ShowError(Loc.T("Keeper_NeedsPassword"));
                break;
            case TwoFactorStep:
                AdmLog.Error(LogCategory.Keeper, "Keeper demande une double authentification non gérée par ADM.");
                ShowError(Loc.T("Keeper_NeedsTwoFactor"));
                break;
            case ReadyToLoginStep:
                break;
            default:
                if (step?.State == AuthState.Restricted)
                {
                    AdmLog.Error(LogCategory.Keeper, "Compte Keeper restreint.");
                    ShowError(Loc.T("Keeper_Restricted"));
                }

                break;
        }
    }

    // ---- 1. SSO page ----

    private async Task ShowSsoAsync(SsoTokenStep sso)
    {
        _ssoStep = sso;
        _tokenSent = false;
        ShowStep(0);
        if (!await EnsureBrowserAsync())
        {
            return;
        }

        BusyPanel.Visibility = Visibility.Collapsed;
        ApprovalPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        BrowserBack.Visibility = Visibility.Visible;
        AddressBar.Visibility = Visibility.Visible;
        PastePanel.Visibility = Visibility.Visible;
        Browser.CoreWebView2.Navigate(sso.SsoLoginUrl);
    }

    private async Task<bool> EnsureBrowserAsync()
    {
        if (_browserReady)
        {
            return true;
        }

        try
        {
            // Same profile folder as the PVWA sign-in: the identity provider's session is shared.
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "WebView2");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder);
            await Browser.EnsureCoreWebView2Async(environment);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            AdmLog.Error(LogCategory.Keeper, "WebView2 (Edge) absent : connexion Keeper impossible.");
            ShowError(Loc.T("Pvwa_NoWebView2"));
            return false;
        }
        catch (Exception ex)
        {
            AdmLog.Error(LogCategory.Keeper, "Navigateur intégré (WebView2) impossible à démarrer.", ex);
            ShowError(Loc.F("Pvwa_BrowserError", ex.Message));
            return false;
        }

        var core = Browser.CoreWebView2;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.SourceChanged += (_, _) => ShowAddress(core.Source);
        core.NewWindowRequested += (_, e) =>
        {
            // Pop-ups of the identity provider open in the same window.
            e.Handled = true;
            core.Navigate(e.Uri);
        };
        core.NavigationCompleted += async (_, e) =>
        {
            if (!e.IsSuccess && !_tokenSent && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
            {
                AdmLog.Error(LogCategory.Keeper, $"Page SSO Keeper en erreur : {e.WebErrorStatus} (HTTP {e.HttpStatusCode}).");
                ShowError(Loc.F("Pvwa_PageError", e.WebErrorStatus));
                return;
            }

            await ReadTokenFromPageAsync();
        };
        core.WebMessageReceived += OnWebMessage;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(TokenScript);
        _browserReady = true;
        return true;
    }

    /// <summary>
    /// Keeper's last SSO page keeps the token in a "token" variable (a string, or an object for an
    /// on-premises SSO) and shows a "Copier" button. This script hands it to ADM as soon as it is set.
    /// </summary>
    private const string TokenScript = """
        (function () {
          var sent = false;
          function send(t) {
            if (sent || t === undefined || t === null || t === '') { return; }
            sent = true;
            window.chrome.webview.postMessage(JSON.stringify({ keeperToken: typeof t === 'string' ? t : JSON.stringify(t) }));
          }
          try {
            if (window.external && typeof window.external === 'object') {
              try { window.external.notify = function (t) { send(t); }; } catch (e) { }
            }
          } catch (e) { }
          var timer = setInterval(function () {
            try { if (typeof token !== 'undefined') { send(token); } } catch (e) { }
            if (sent) { clearInterval(timer); }
          }, 400);
        })();
        """;

    private async Task ReadTokenFromPageAsync()
    {
        if (_tokenSent || !_browserReady)
        {
            return;
        }

        try
        {
            var json = await Browser.CoreWebView2.ExecuteScriptAsync(
                "(function(){try{if(typeof token==='undefined'||token===null){return null;}return typeof token==='string'?token:JSON.stringify(token);}catch(e){return null;}})()");
            if (JsonSerializer.Deserialize<string?>(json) is { Length: > 0 } token)
            {
                await SendTokenAsync(token);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ObjectDisposedException)
        {
            // Not Keeper's page.
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var json = JsonDocument.Parse(e.TryGetWebMessageAsString());
            if (json.RootElement.TryGetProperty("keeperToken", out var token) && token.GetString() is { Length: > 0 } value)
            {
                _ = SendTokenAsync(value);
            }
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or InvalidOperationException)
        {
            // Not ours.
        }
    }

    private void OnPasteToken(object sender, RoutedEventArgs e)
    {
        var token = TokenBox.Text.Trim().Trim('"');
        if (token.Length > 0)
        {
            _ = SendTokenAsync(token);
        }
    }

    private async Task SendTokenAsync(string token)
    {
        if (_tokenSent || _ssoStep is not { } sso)
        {
            return;
        }

        _tokenSent = true;
        ErrorBand.Visibility = Visibility.Collapsed;
        ShowBusy(Loc.T("Keeper_CheckingToken"));
        try
        {
            await sso.SetSsoToken(token);
        }
        catch (Exception ex) when (IsKeeperError(ex) || ex is FormatException or JsonException or ArgumentException)
        {
            _tokenSent = false;
            AdmLog.Error(LogCategory.Keeper, "Jeton SSO refusé par Keeper.", ex);
            ShowError(Loc.F("Keeper_Error", ex.Message));
            return;
        }

        await OnStepAsync();
    }

    private void ShowAddress(string url)
    {
        AddressText.Text = url;
        var https = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        LockGlyph.Text = https ? "" : "";
        // Theme brush names, not texts.
        var brush = https ? "Success" : "Danger";
        LockGlyph.SetResourceReference(TextBlock.ForegroundProperty, brush);
    }

    // ---- 2. Device approval (first time) ----

    private void ShowApproval()
    {
        ShowStep(1);
        BusyPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Collapsed;
        BrowserBack.Visibility = Visibility.Collapsed;
        AddressBar.Visibility = Visibility.Collapsed;
        PastePanel.Visibility = Visibility.Collapsed;
        ApprovalPanel.Visibility = Visibility.Visible;
        ApprovalStatus.Text = Loc.T("Keeper_ApprovalWaiting");
        PushButton.IsEnabled = true;
        AdminButton.IsEnabled = true;
        _approvalTimer.Start();

        // With Keeper Automator, the request to the admins is approved at once: send it now.
        if (!_adminAsked && _client.Auth.Step is SsoDataKeyStep)
        {
            OnApproveAdmin(this, new RoutedEventArgs());
        }
    }

    private async void OnApprovePush(object sender, RoutedEventArgs e)
    {
        PushButton.IsEnabled = false;
        try
        {
            switch (_client.Auth.Step)
            {
                case SsoDataKeyStep data:
                    await data.RequestDataKey(DataKeyShareChannel.KeeperPush);
                    break;
                case DeviceApprovalStep device:
                    await device.SendPush(DeviceApprovalChannel.KeeperPush);
                    break;
            }

            ApprovalStatus.Text = Loc.T("Keeper_ApprovalPushSent");
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            PushButton.IsEnabled = true;
            ApprovalStatus.Text = Loc.F("Keeper_Error", ex.Message);
        }
    }

    private async void OnApproveAdmin(object sender, RoutedEventArgs e)
    {
        if (_client.Auth.Step is not SsoDataKeyStep data)
        {
            AdminButton.IsEnabled = false;
            return;
        }

        _adminAsked = true;
        AdminButton.IsEnabled = false;
        try
        {
            await data.RequestDataKey(DataKeyShareChannel.AdminApproval);
            ApprovalStatus.Text = Loc.T("Keeper_ApprovalAdminSent");
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            AdminButton.IsEnabled = true;
            ApprovalStatus.Text = Loc.F("Keeper_Error", ex.Message);
        }
    }

    /// <summary>Asks Keeper again whether the device was approved (backup of the push notification).</summary>
    private async Task ResumeApprovalAsync()
    {
        try
        {
            switch (_client.Auth.Step)
            {
                case SsoDataKeyStep data:
                    await data.Resume();
                    break;
                case DeviceApprovalStep device:
                    await device.Resume();
                    break;
                default:
                    _approvalTimer.Stop();
                    break;
            }
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            // Not approved yet, or network hiccup: asked again at the next tick.
        }
    }

    // ---- 3. Vault ----

    private async Task OpenVaultAsync()
    {
        ShowStep(2);
        ShowBusy(Loc.T("Keeper_ReadingVault"));
        try
        {
            await _client.OpenVaultAsync();
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            AdmLog.Error(LogCategory.Keeper, "Ouverture du coffre Keeper en échec.", ex);
            ShowError(Loc.F("Keeper_Error", ex.Message));
            return;
        }

        _done = true;
        DialogResult = true;
    }

    // ---- Display ----

    private static bool IsKeeperError(Exception ex) =>
        ex is KeeperApiException or KeeperAuthFailed or KeeperStartLoginException or KeeperInvalidDeviceToken or KeeperCanceled
            or HttpRequestException or IOException or TaskCanceledException or InvalidOperationException
            or System.Security.Cryptography.CryptographicException;

    private void ShowBusy(string text)
    {
        BusyText.Text = text;
        BusyPanel.Visibility = Visibility.Visible;
        ApprovalPanel.Visibility = Visibility.Collapsed;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBand.Visibility = Visibility.Visible;
        RetryButton.Visibility = Visibility.Visible;
        BusyPanel.Visibility = Visibility.Collapsed;
        _approvalTimer.Stop();
        _shownStep = null;
    }

    private Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    private void ShowStep(int current)
    {
        StepsPanel.Children.Clear();
        var names = new[] { Loc.T("Keeper_StepSso"), Loc.T("Keeper_StepApproval"), Loc.T("Keeper_StepOpen") };
        for (var i = 0; i < names.Length; i++)
        {
            if (i > 0)
            {
                StepsPanel.Children.Add(new Border { Width = 30, Height = 1, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Background = Res("CardBorder") });
            }

            var done = i < current;
            var now = i == current;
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
}
