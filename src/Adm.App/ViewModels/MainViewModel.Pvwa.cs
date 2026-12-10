using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Pvwa;

namespace Adm.App.ViewModels;

/// <summary>
/// "PVWA (SSO)" PSM method: no PSM login. ADM signs in to the PVWA (SSO, same session as the
/// emergency accounts), finds the support account by "compte + machine" (name or beginning of the
/// name, in the domain of the machine), then asks the PVWA to open the PSM session on the machine
/// (PSMConnect with PSMRemoteMachine), like the PVWA web page. No reason is asked.
/// </summary>
public sealed partial class MainViewModel
{
    private async Task ConnectPvwaAsync(ConnectionEntry entry, ResolvedConnection resolved, Platform platform)
    {
        if (string.IsNullOrWhiteSpace(platform.PvwaUrl))
        {
            _dialogs.ShowError(Loc.F("Pvwa_NoUrl", Adm.Core.Storage.AppPaths.ItConfigFile));
            return;
        }

        PvwaSupportAccount? account;
        IsBusy = true;
        Status = Loc.F("Pvwa_Searching", resolved.Account);
        try
        {
            account = await FindSupportAccountAsync(entry, resolved, platform);
        }
        catch (PvwaException ex)
        {
            _dialogs.ShowError(ex.Message);
            return;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }

        if (account is null)
        {
            return;
        }

        var label = $"{account.Account.UserName} @ {account.Account.Address}";
        var connection = await RequestPvwaConnectionAsync(platform, account.Account, resolved);
        if (connection is null)
        {
            return;
        }

        var path = EntryVisuals.Path(_workspace, entry.ParentId);
        var stripe = EntryVisuals.FolderColor(_workspace, entry.ParentId);
        if (connection.Gateway is { } gateway)
        {
            // PVWA set to open sessions in the browser: built-in browser tab.
            var web = new GatewayTabViewModel(account.Account, gateway, stripe ?? string.Empty, entry,
                $"{label} · {resolved.TargetAddress} · {Loc.T("Session_ViaPvwa")} · HTML5");
            web.CloseRequested += (_, _) => CloseTab(web);
            Tabs.Add(web);
            SelectedTab = web;
            _workspace.Data.AddHistory(entry, account.Account.UserName, DateTimeOffset.Now);
            SaveQuietly();
            RefreshHome();
            return;
        }

        var tab = SessionTabViewModel.ForPvwa(resolved, label, path, stripe);
        tab.CloseRequested += (_, _) => CloseTab(tab);
        tab.RenewTicket = async () =>
        {
            try
            {
                var fresh = await RequestPvwaConnectionAsync(platform, account.Account, resolved, showErrors: false);
                return fresh?.Rdp is { } again ? (again, PvwaDetail(account)) : null;
            }
            catch (PvwaException ex)
            {
                tab.OnFailed(ex.Message);
                return null;
            }
        };
        Tabs.Add(tab);
        SelectedTab = tab;
        tab.PsmStep.Detail = $"{connection.Rdp!.Server}:{connection.Rdp.Port}";
        tab.History = _workspace.Data.AddHistory(entry, account.Account.UserName, DateTimeOffset.Now);
        SaveQuietly();
        tab.Start(connection.Rdp, PvwaDetail(account));
        RefreshHome();
    }

    private static string PvwaDetail(PvwaSupportAccount account) =>
        $"{account.Account.UserName} @ {account.Account.Address} · {account.Account.SafeName}";

    /// <summary>Platforms whose PVWA asked for a reason, while ADM runs (asked before connecting next time).</summary>
    private readonly HashSet<string> _pvwaReasonRequired = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Last reason typed (prefilled next time); memory only.</summary>
    private string _lastPvwaReason = string.Empty;

    private static bool IsReasonMissing(PvwaException ex) =>
        ex.Status == System.Net.HttpStatusCode.BadRequest && ex.Message.Contains("Reason", StringComparison.OrdinalIgnoreCase);

    /// <summary>PSMConnect for the account on the machine of the entry; null when the sign-in was cancelled or it failed (message shown).</summary>
    private async Task<PsmConnection?> RequestPvwaConnectionAsync(Platform platform, PvwaAccount account, ResolvedConnection resolved, bool showErrors = true)
    {
        var subtitle = $"{account.UserName} → {resolved.TargetAddress}";
        var reason = string.Empty;
        if (_pvwaReasonRequired.Contains(platform.Id))
        {
            if (_dialogs.AskConnectionReason(subtitle, _lastPvwaReason) is not { } asked)
            {
                return null;
            }

            reason = _lastPvwaReason = asked;
        }

        IsBusy = true;
        Status = Loc.F("Emergency_Connecting", account.UserName, resolved.TargetAddress);
        try
        {
            try
            {
                return await CallPvwaAsync(
                    c => c.PsmConnectAsync(account.Id, reason, resolved.Entry.ConnectionComponent, remoteMachine: resolved.TargetAddress),
                    platform.PvwaUrl);
            }
            catch (PvwaException ex) when (reason.Length == 0 && IsReasonMissing(ex))
            {
                // The PVWA platform requires a reason ("Missing mandatory parameter - Reason"):
                // ask it, then ask it directly next time for this platform.
                _pvwaReasonRequired.Add(platform.Id);
                IsBusy = false;
                if (_dialogs.AskConnectionReason(subtitle, _lastPvwaReason) is not { } asked)
                {
                    return null;
                }

                reason = _lastPvwaReason = asked;
                IsBusy = true;
                return await CallPvwaAsync(
                    c => c.PsmConnectAsync(account.Id, reason, resolved.Entry.ConnectionComponent, remoteMachine: resolved.TargetAddress),
                    platform.PvwaUrl);
            }
        }
        catch (PvwaException ex) when (showErrors)
        {
            _dialogs.ShowError(ex.Message);
            return null;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }
    }

    /// <summary>
    /// The account remembered for the entry when the search is the same; else the search: one
    /// account = it, none = offer to search all domains, several = the list.
    /// </summary>
    private async Task<PvwaSupportAccount?> FindSupportAccountAsync(ConnectionEntry entry, ResolvedConnection resolved, Platform platform)
    {
        var name = resolved.Account.Trim();
        var domain = PvwaSupport.DomainOf(resolved.TargetAddress);
        if (domain.Length == 0)
        {
            // Short name: the domain of the folder ($DOMAIN_NAME$), when there is one.
            var folderDomain = _workspace.Expand("$DOMAIN_NAME$", entry.ParentId, out var missing, entry.Name);
            domain = missing.Count == 0 ? folderDomain.Trim() : string.Empty;
        }

        var key = $"{name}|{domain}".ToLowerInvariant();
        if (entry.PvwaAccountId is { Length: > 0 } rememberedId && entry.PvwaAccountKey == key)
        {
            return new PvwaSupportAccount(
                new PvwaAccount(rememberedId, entry.PvwaAccountLabel?.Split(" @ ")[0] ?? name, domain, string.Empty, string.Empty, string.Empty),
                PvwaLock.Unknown);
        }

        var filters = platform.AccountSafeFilters();
        var found = await CallPvwaAsync(c => c.SearchSupportAccountsAsync(name, domain, filters), platform.PvwaUrl);
        if (found is null)
        {
            return null;
        }

        string info;
        if (found.Count == 0 && domain.Length > 0)
        {
            if (!_dialogs.Confirm(Loc.F("PvwaAcc_NoneTitle", name, domain) + Environment.NewLine + Loc.T("PvwaAcc_NoneText")
                + Environment.NewLine + Environment.NewLine + Loc.T("PvwaAcc_SearchAll") + " ?"))
            {
                return null;
            }

            found = await CallPvwaAsync(c => c.SearchSupportAccountsAsync(name, string.Empty, filters), platform.PvwaUrl);
            if (found is null)
            {
                return null;
            }

            info = Loc.F("PvwaAcc_InfoNoDomain", resolved.TargetAddress, found.Count, name);
        }
        else if (domain.Length == 0)
        {
            info = Loc.F("PvwaAcc_InfoNoDomain", resolved.TargetAddress, found.Count, name);
        }
        else
        {
            var locked = found.Count(a => a.Lock.IsLocked);
            info = locked > 0
                ? Loc.F("PvwaAcc_InfoManyLocked", name, resolved.TargetAddress, found.Count, domain, locked)
                : Loc.F("PvwaAcc_InfoMany", name, resolved.TargetAddress, found.Count, domain);
        }

        if (found.Count == 0)
        {
            _dialogs.ShowError(Loc.F("PvwaAcc_NoneAnywhere", name));
            return null;
        }

        PvwaSupportAccount chosen;
        var remember = true;
        if (found.Count == 1 && domain.Length > 0)
        {
            chosen = found[0];
        }
        else if (_dialogs.PickPvwaAccount(entry.Name, info, name, found) is { } picked)
        {
            chosen = picked.Account;
            remember = picked.Remember;
        }
        else
        {
            return null;
        }

        if (remember)
        {
            entry.PvwaAccountId = chosen.Account.Id;
            entry.PvwaAccountLabel = $"{chosen.Account.UserName} @ {chosen.Account.Address} · {chosen.Account.SafeName}";
            entry.PvwaAccountKey = key;
            SaveQuietly();
        }

        return chosen;
    }
}
