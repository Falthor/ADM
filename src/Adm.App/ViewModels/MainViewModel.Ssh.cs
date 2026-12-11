using System.Text;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Pvwa;
using Adm.Core.Ssh;

namespace Adm.App.ViewModels;

/// <summary>
/// Linux servers (PSM-SSH on a platform with a PSMP): the MFA caching key comes from the PVWA (SSO)
/// and stays in memory, DPAPI-encrypted, until it expires or ADM closes; the session opens in a
/// terminal tab through the PSMP ("login@compte#adresse@serveur").
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The key in each format, encrypted (DPAPI, current user), and its end of validity.</summary>
    private Dictionary<string, byte[]>? _sshKey;
    private DateTimeOffset? _sshKeyExpires;
    private string? _sshKeyPvwa;

    /// <summary>CyberArk login used in the PSMP string, per platform, found once per ADM run.</summary>
    private readonly Dictionary<string, string> _psmpLogins = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Top bar: an SSH key is held.</summary>
    public bool HasSshKey => _sshKey is not null && !SshKeyExpired;

    private bool SshKeyExpired => _sshKeyExpires is { } end && end <= DateTimeOffset.Now.AddSeconds(30);

    /// <summary>"Clé SSH valide jusqu'à 02:30" (or "Clé SSH active" when the PVWA gave no end).</summary>
    public string SshKeyLabel => _sshKeyExpires is { } end
        ? Loc.F("Ssh_KeyUntil", MfaSshKey.WhenText(end.ToLocalTime(), DateTimeOffset.Now))
        : Loc.T("Ssh_KeyActive");

    /// <summary>Pill menu: get a new key now.</summary>
    public RelayCommand RenewSshKeyCommand => _renewSshKey ??= new RelayCommand(async _ =>
    {
        ForgetSshKey();
        await SshKeyAsync(_workspace.ItConfig.ResolveEmergencyPvwaUrl());
    });

    private RelayCommand? _renewSshKey;

    /// <summary>Pill menu: forget the key (the next SSH connection asks for a new one).</summary>
    public RelayCommand ForgetSshKeyCommand => _forgetSshKey ??= new RelayCommand(_ => ForgetSshKey());

    private RelayCommand? _forgetSshKey;

    private void RaiseSshKeyState()
    {
        OnPropertyChanged(nameof(HasSshKey));
        OnPropertyChanged(nameof(SshKeyLabel));
    }

    internal void ForgetSshKey()
    {
        _sshKey = null;
        _sshKeyExpires = null;
        _sshKeyPvwa = null;
        RaiseSshKeyState();
    }

    /// <summary>The kept key, else a new one from the PVWA (signs in first if needed). Null: cancelled or failed (message shown).</summary>
    private async Task<MfaSshKey?> SshKeyAsync(string pvwaUrl)
    {
        if (_sshKey is { } kept && !SshKeyExpired && string.Equals(_sshKeyPvwa, pvwaUrl, StringComparison.OrdinalIgnoreCase))
        {
            var keys = kept.ToDictionary(k => k.Key, k => Encoding.UTF8.GetString(Secrets.UnprotectBytes(k.Value) ?? Array.Empty<byte>()));
            if (keys.Values.All(v => v.Length > 0))
            {
                return new MfaSshKey(keys, _sshKeyExpires);
            }
        }

        ForgetSshKey();
        IsBusy = true;
        Status = Loc.T("Ssh_GettingKey");
        try
        {
            var key = await CallPvwaAsync(c => c.GenerateMfaSshKeyAsync(), pvwaUrl);
            if (key is null)
            {
                return null;
            }

            _sshKey = key.PrivateKeys.ToDictionary(k => k.Key, k => Secrets.ProtectBytes(Encoding.UTF8.GetBytes(k.Value)), StringComparer.OrdinalIgnoreCase);
            _sshKeyExpires = key.ExpiresAt;
            _sshKeyPvwa = pvwaUrl;
            RaiseSshKeyState();
            return key;
        }
        catch (PvwaException ex)
        {
            AdmLog.Error(LogCategory.Pvwa, $"Clé MFA SSH non obtenue (HTTP {(int?)ex.Status}).", ex);
            _dialogs.ShowError(Loc.F("Ssh_KeyFailed", ex.Message));
            return null;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }
    }

    /// <summary>
    /// CyberArk login of the PSMP string: the PSM login of the platform (Paramètres &gt; Connexion
    /// PSM: typed by hand, KeePass or Keeper, only the login is used), else the user of the PVWA session.
    /// </summary>
    private async Task<string?> PsmpLoginAsync(ConnectionEntry entry, Platform platform, string pvwaUrl)
    {
        if (_psmpLogins.TryGetValue(platform.Id, out var known))
        {
            return known;
        }

        string? login = null;
        switch (_settings.LoginModeOf(platform.Id))
        {
            case PsmLoginMode.Manual:
                login = _settings.PlatformManualLogins[platform.Id];
                break;
            case PsmLoginMode.KeePass or PsmLoginMode.Keeper when _settings.PlatformKeePassCredentials.TryGetValue(platform.Id, out var credentialId):
                login = (await ReadCredentialAsync(credentialId, entry.Name))?.Credential.UserName;
                if (login is null)
                {
                    return null;
                }

                break;
        }

        if (string.IsNullOrWhiteSpace(login))
        {
            try
            {
                login = await CallPvwaAsync(c => c.CurrentUserNameAsync(), pvwaUrl);
            }
            catch (PvwaException)
            {
                login = null;
            }
        }

        if (string.IsNullOrWhiteSpace(login))
        {
            login = _dialogs.AskText(Loc.T("Ssh_LoginTitle"), Loc.F("Ssh_LoginLabel", platform.Name), string.Empty)?.Trim();
            if (string.IsNullOrWhiteSpace(login))
            {
                return null;
            }
        }

        _psmpLogins[platform.Id] = login.Trim();
        return login.Trim();
    }

    /// <summary>PSM-SSH through the PSMP: a terminal tab; the key and the login are got when the terminal is ready.</summary>
    private void ConnectPsmp(ConnectionEntry entry, ResolvedConnection resolved, Platform platform)
    {
        var pvwaUrl = string.IsNullOrWhiteSpace(platform.PvwaUrl) ? _workspace.ItConfig.ResolveEmergencyPvwaUrl() : platform.PvwaUrl.Trim();
        if (pvwaUrl.Length == 0)
        {
            AdmLog.Error(LogCategory.Config, $"Plateforme {platform.Id} : aucune URL PVWA pour la clé SSH (configuration IT).", null, entry.Id);
            _dialogs.ShowError(Loc.F("Pvwa_NoUrl", Adm.Core.Storage.AppPaths.ItConfigFile));
            return;
        }

        var preview = PsmpTarget.For(resolved, _psmpLogins.GetValueOrDefault(platform.Id) ?? "…");
        var tab = new SshTabViewModel(entry, preview.Display, EntryVisuals.Path(_workspace, entry.ParentId), EntryVisuals.FolderColor(_workspace, entry.ParentId));
        tab.CloseRequested += (_, _) => CloseTab(tab);
        tab.Open = async (columns, rows) =>
        {
            var login = await PsmpLoginAsync(entry, platform, pvwaUrl);
            if (login is null)
            {
                return null;
            }

            var target = PsmpTarget.For(resolved, login);
            tab.SetDetails(target.Display);
            for (var attempt = 0; ; attempt++)
            {
                var key = await SshKeyAsync(pvwaUrl);
                if (key is null)
                {
                    return null;
                }

                var session = new PsmpSession(target, key)
                {
                    LogEntryId = entry.Id,
                    LogSessionId = tab.SessionId,
                    TrustHostKey = TrustSshHost,
                    AnswerPrompts = AnswerSshPrompts,
                };
                try
                {
                    await session.ConnectAsync(columns, rows);
                    if (tab.History is null)
                    {
                        tab.History = _workspace.Data.AddHistory(entry, resolved.Account, DateTimeOffset.Now);
                        _settings.RememberSshAccount(resolved.Account);
                        SaveQuietly();
                        SaveSettingsQuietly();
                        RefreshHome();
                    }

                    return session;
                }
                catch (SshKeyRefusedException) when (attempt == 0)
                {
                    AdmLog.Warn(LogCategory.Security, "Clé MFA refusée par le PSMP (expirée ou révoquée) : nouvelle clé demandée.", null, entry.Id, tab.SessionId);
                    // Expired or revoked key: a new one (new MFA), then once more.
                    session.Dispose();
                    ForgetSshKey();
                }
                catch
                {
                    session.Dispose();
                    throw;
                }
            }
        };
        Tabs.Add(tab);
        SelectedTab = tab;
    }

    /// <summary>First connection to a PSMP: its key is remembered. Later, a different key is refused.</summary>
    private bool TrustSshHost(string host, string fingerprint)
    {
        if (_settings.SshHostKeys.TryGetValue(host, out var known))
        {
            if (string.Equals(known, fingerprint, StringComparison.Ordinal))
            {
                return true;
            }

            AdmLog.Warn(LogCategory.Security, $"Empreinte du PSMP différente de celle connue (connue {known}, reçue {fingerprint}) : confirmation demandée.");

            return System.Windows.Application.Current.Dispatcher.Invoke(() => _dialogs.Confirm(Loc.F("Ssh_HostKeyChanged", host, known, fingerprint)));
        }

        AdmLog.Info(LogCategory.Security, $"Première connexion au PSMP : empreinte {fingerprint} mémorisée.");
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            _settings.SshHostKeys[host] = fingerprint;
            SaveSettingsQuietly();
        });
        return true;
    }

    /// <summary>Questions of the PSMP during sign-in (reason, ticket…), one window per question.</summary>
    private IReadOnlyList<string>? AnswerSshPrompts(string title, IReadOnlyList<SshPrompt> prompts) =>
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            var answers = new List<string>();
            foreach (var prompt in prompts)
            {
                var answer = _dialogs.AskText(string.IsNullOrWhiteSpace(title) ? "PSMP" : title, prompt.Text.Trim(), string.Empty);
                if (answer is null)
                {
                    return null;
                }

                answers.Add(answer);
            }

            return (IReadOnlyList<string>?)answers;
        });

    /// <summary>Accounts typed for Linux entries: the user's recent ones.</summary>
    internal IReadOnlyList<string> RecentSshAccounts() => _settings.RecentSshAccounts;

    /// <summary>Search of "compte # adresse" in CyberArk (needs the PVWA session; never asks to sign in while typing).</summary>
    internal async Task<IReadOnlyList<SshAccountChoice>> SearchSshAccountsAsync(string text, CancellationToken cancel)
    {
        if (_pvwa is not { Remaining.TotalSeconds: > 0 } session || text.Trim().Length < 3)
        {
            return Array.Empty<SshAccountChoice>();
        }

        try
        {
            var found = await session.Client.SearchAccountsAsync(text.Trim(), cancel: cancel);
            session.Touch();
            return found
                .Where(a => a.UserName.Length > 0)
                .Select(a => new SshAccountChoice($"{a.UserName}#{a.Address}".TrimEnd('#'), a.PlatformId.Length > 0 ? a.PlatformId : a.SafeName))
                .DistinctBy(c => c.Value, StringComparer.OrdinalIgnoreCase)
                .Take(20)
                .ToList();
        }
        catch (Exception ex) when (ex is PvwaException or System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            return Array.Empty<SshAccountChoice>();
        }
    }
}

/// <summary>A "compte # adresse" proposed in the account field, with where it comes from (platform, "récent").</summary>
public sealed record SshAccountChoice(string Value, string Source)
{
    public override string ToString() => Value;
}
