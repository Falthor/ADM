using System.Net.Http;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Pvwa;
using Adm.Core.Storage;

namespace Adm.App.ViewModels;

/// <summary>Emergency accounts through the PVWA REST API (rail button, right-click, Ctrl+Shift+E).</summary>
public sealed partial class MainViewModel
{
    private PvwaSession? _pvwa;

    /// <summary>Current PVWA session, null when signed out.</summary>
    public PvwaSession? Pvwa => _pvwa;

    /// <summary>Rail "Emergency": opens the tab, empty search.</summary>
    private void OpenEmergency() => _ = OpenEmergencyAsync(string.Empty, null);

    /// <summary>Right-click "Connexion emergency…": the tab, searched with the entry's address.</summary>
    private void OpenEmergencyForSelection()
    {
        if (SelectedEntry is SessionEntry entry)
        {
            _ = OpenEmergencyAsync(_workspace.AddressOf(entry), entry.Name);
        }
        else
        {
            OpenEmergency();
        }
    }

    private async Task OpenEmergencyAsync(string search, string? sourceName)
    {
        if (Tabs.OfType<EmergencyTabViewModel>().FirstOrDefault() is { } tab)
        {
            SelectedTab = tab;
            if (search.Length > 0)
            {
                await tab.UseAsync(search, sourceName);
            }

            return;
        }

        tab = new EmergencyTabViewModel(this, search, sourceName);
        Tabs.Add(tab);
        SelectedTab = tab;
        if (search.Length > 0)
        {
            await tab.UseAsync(search, sourceName);
        }
    }

    /// <summary>Signs in (PingID then PVWA, in the built-in browser) when there is no session yet.</summary>
    /// <param name="pvwaUrl">PVWA to use (a "PVWA (SSO)" platform); null = the emergency PVWA.</param>
    internal Task<PvwaSession?> EnsurePvwaAsync(string? pvwaUrl = null)
    {
        var url = string.IsNullOrWhiteSpace(pvwaUrl) ? _workspace.ItConfig.ResolveEmergencyPvwaUrl() : pvwaUrl.Trim();
        if (_pvwa is { Remaining.TotalSeconds: > 0 } current
            && (url.Length == 0 || string.Equals(current.BaseUrl, PvwaClient.Normalize(url), StringComparison.OrdinalIgnoreCase)))
        {
            return Task.FromResult<PvwaSession?>(_pvwa);
        }

        ForgetPvwa();
        if (url.Length == 0)
        {
            _dialogs.ShowError(Loc.F("Pvwa_NoUrl", AppPaths.ItConfigFile));
            return Task.FromResult<PvwaSession?>(null);
        }

        var signIn = _dialogs.SignInPvwa(url, _workspace.ItConfig.EmergencySamlStartUrl, _workspace.ItConfig.EmergencySamlApiLogon);
        if (signIn is null)
        {
            return Task.FromResult<PvwaSession?>(null);
        }

        _pvwa = new PvwaSession(new PvwaClient(url, signIn.Token, cookies: signIn.Cookies, headers: signIn.Headers), Environment.UserName, url);
        RefreshEmergencyTabs();
        return Task.FromResult<PvwaSession?>(_pvwa);
    }

    /// <summary>
    /// Runs a PVWA call, signing in first if needed. A session refused by the PVWA (expired)
    /// asks to sign in again once, then retries. Null when the user cancelled the sign-in.
    /// </summary>
    internal async Task<T?> CallPvwaAsync<T>(Func<PvwaClient, Task<T>> call, string? pvwaUrl = null)
        where T : class
    {
        for (var attempt = 0; ; attempt++)
        {
            if (await EnsurePvwaAsync(pvwaUrl) is not { } session)
            {
                return null;
            }

            try
            {
                var result = await call(session.Client);
                session.Touch();
                return result;
            }
            catch (PvwaException ex) when (ex.IsUnauthorized && attempt == 0)
            {
                ForgetPvwa();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                throw new PvwaException(Loc.F("Pvwa_Unreachable", ex.Message));
            }
        }
    }

    /// <summary>"Se déconnecter": ends the PVWA session and forgets the token.</summary>
    internal async Task SignOutPvwaAsync()
    {
        if (_pvwa is { } session)
        {
            await session.Client.LogoffAsync();
        }

        ForgetPvwa();
    }

    /// <summary>Forgets the token (expired, refused, signed out or ADM closing).</summary>
    internal void ForgetPvwa()
    {
        if (_pvwa is null)
        {
            return;
        }

        _pvwa.Dispose();
        _pvwa = null;
        RefreshEmergencyTabs();
    }

    /// <summary>Called when the main window closes: ends the PVWA session (best effort).</summary>
    /// <summary>Signs out of the PVWA (ADM closes). Runs off the UI thread so ADM can wait for it briefly while exiting.</summary>
    public Task EndPvwa()
    {
        var logoff = Task.CompletedTask;
        if (_pvwa is { } session)
        {
            logoff = Task.Run(() => session.Client.LogoffAsync());
        }

        _pvwa = null;
        return logoff;
    }

    private void RefreshEmergencyTabs()
    {
        foreach (var tab in Tabs.OfType<EmergencyTabViewModel>())
        {
            tab.RefreshSession();
        }
    }

    /// <summary>Opens the PSM-RDP session given by the PVWA in an ADM tab (orange, no history).</summary>
    internal void OpenEmergencySession(PvwaAccount account, RdpSessionSettings settings)
    {
        var tab = SessionTabViewModel.ForEmergency(account, "#F0A35E");
        tab.CloseRequested += (_, _) => CloseTab(tab);
        tab.PsmStep.Detail = $"{settings.Server}:{settings.Port}";
        Tabs.Add(tab);
        SelectedTab = tab;
        tab.Start(settings, Loc.F("Emergency_StepDetail", account.SafeName));
        RefreshHome();
    }

    /// <summary>Opens an HTML5 gateway session of the PVWA in an ADM tab (built-in browser, orange, no history).</summary>
    internal void OpenGatewaySession(PvwaAccount account, PsmGateway gateway)
    {
        var tab = new GatewayTabViewModel(account, gateway, "#F0A35E");
        tab.CloseRequested += (_, _) => CloseTab(tab);
        Tabs.Add(tab);
        SelectedTab = tab;
        RefreshHome();
    }
}
