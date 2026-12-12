using System.IO;
using System.Net.Http;
using Adm.App.Infrastructure;
using Adm.Core.KeePass;
using Adm.Core.Keeper;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Storage;
using KeeperSecurity.Authentication;

namespace Adm.App.ViewModels;

/// <summary>
/// Keeper vault for the PSM login: opened once by SSO (built-in browser), kept in memory until
/// ADM closes, read like the KeePass Identifiants (record, selection, or the vault's list).
/// </summary>
public sealed partial class MainViewModel
{
    private KeeperClient? _keeper;

    /// <summary>Name of the vault's root in the lists ("Mon coffre").</summary>
    private static string KeeperRoot => Loc.T("Keeper_MyVault");

    private static ProtectedConfigurationLoader KeeperDeviceStore() =>
        new(AppPaths.KeeperDeviceFile, Secrets.ProtectBytes, Secrets.UnprotectBytes);

    /// <summary>The Keeper session of this ADM, recreated when the data center changed.</summary>
    private KeeperClient KeeperFor(string server)
    {
        server = string.IsNullOrWhiteSpace(server) ? UserSettings.DefaultKeeperServer : server.Trim();
        if (_keeper is null || !string.Equals(_keeper.Server, server, StringComparison.OrdinalIgnoreCase))
        {
            _keeper?.Dispose();
            _keeper = new KeeperClient(server, KeeperDeviceStore());
        }

        return _keeper;
    }

    /// <summary>
    /// The vault open for <paramref name="email"/>: at once when already open, else the "Connexion à
    /// Keeper" window (SSO page, device approval). False = cancelled or failed (already shown).
    /// </summary>
    private bool EnsureKeeperOpen(string email, string server)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            AdmLog.Warn(LogCategory.Keeper, "E-mail Keeper non renseigné (Paramètres › Keeper).");
            _dialogs.ShowError(Loc.T("Keeper_NoEmail"));
            return false;
        }

        var client = KeeperFor(server);
        if (client.IsOpen && string.Equals(client.UserName, email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (client.IsOpen)
        {
            // Another account was typed in Paramètres > Keeper: sign in again.
            _ = client.LogoutAsync();
        }

        var opened = _dialogs.SignInKeeper(client, email.Trim());
        OnPropertyChanged(nameof(KeeperToolTip));
        return opened;
    }

    /// <summary>State of the Keeper vault, for the status bar and Paramètres &gt; Keeper.</summary>
    public string KeeperToolTip => _keeper is { IsOpen: true } k ? Loc.F("Keeper_OpenAs", k.UserName) : Loc.T("Keeper_Closed");

    /// <summary>Reads the vault again (records added or shared since).</summary>
    private async Task<KeePassTree?> KeeperTreeAsync(bool refresh)
    {
        if (_keeper is not { IsOpen: true } client)
        {
            return null;
        }

        try
        {
            if (refresh)
            {
                IsBusy = true;
                Status = Loc.T("Keeper_Reading");
                await client.RefreshAsync();
            }

            return client.Tree(KeeperRoot);
        }
        catch (Exception ex) when (IsKeeperError(ex))
        {
            AdmLog.Error(LogCategory.Keeper, "Lecture du coffre Keeper en échec.", ex);
            _dialogs.ShowError(Loc.F("Keeper_Error", ex.Message));
            return null;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }
    }

    /// <summary>
    /// Login of Keeper Identifiants: the record itself, one of the selection (last used first) or one
    /// of the vault's list. Null = cancelled or error (already shown).
    /// </summary>
    internal async Task<BridgeEntry?> ReadKeeperCredentialAsync(KeePassCredential credential, string forName)
    {
        if (!EnsureKeeperOpen(_settings.KeeperEmail, UserSettings.DefaultKeeperServer))
        {
            return null;
        }

        string? uid;
        switch (credential.Mode)
        {
            case KeePassCredentialMode.Selection when credential.Entries.Count > 1:
                uid = _dialogs.ChooseKeePassAccount(credential, "Keeper", forName)?.Uuid;
                break;
            case KeePassCredentialMode.List:
                var tree = await KeeperTreeAsync(refresh: false);
                if (tree is null)
                {
                    return null;
                }

                uid = _dialogs.PickKeePassEntry(
                    tree.Subtree(credential.GroupPath),
                    forName,
                    "Keeper",
                    async () => (await KeeperTreeAsync(refresh: true))?.Subtree(credential.GroupPath),
                    credential.LastUsedUuid,
                    keeper: true)?.Uuid;
                break;
            default:
                uid = credential.Entries.FirstOrDefault()?.Uuid;
                if (uid is null)
                {
                    AdmLog.Warn(LogCategory.Keeper, $"Identifiant {credential.Id} : aucun enregistrement Keeper choisi.");
                    _dialogs.ShowError(Loc.F("Keeper_CredEmpty", credential.Name));
                    return null;
                }

                break;
        }

        if (uid is null)
        {
            return null;
        }

        BridgeEntry read;
        try
        {
            read = _keeper!.Read(uid, KeeperRoot);
        }
        catch (KeeperRecordNotFoundException)
        {
            // Maybe added or shared after the vault was opened: read it again once.
            await KeeperTreeAsync(refresh: true);
            try
            {
                read = _keeper!.Read(uid, KeeperRoot);
            }
            catch (KeeperRecordNotFoundException)
            {
                AdmLog.Warn(LogCategory.Keeper, $"Identifiant {credential.Id} : enregistrement Keeper introuvable (supprimé ou plus partagé).");
                _dialogs.ShowError(Loc.F("Keeper_RecordMissing", credential.Name));
                return null;
            }
        }

        if (credential.Mode != KeePassCredentialMode.Entry
            && !string.Equals(credential.LastUsedUuid, read.UuidHex, StringComparison.Ordinal))
        {
            credential.LastUsedUuid = read.UuidHex;
            SaveSettingsQuietly();
        }

        return read;
    }

    private static bool IsKeeperError(Exception ex) =>
        ex is KeeperApiException or KeeperAuthFailed or HttpRequestException or IOException or TaskCanceledException or InvalidOperationException;

    /// <summary>Paramètres &gt; Keeper: sign in, sign out, forget the device, read the vault.</summary>
    private sealed class KeeperSession : IKeeperSession
    {
        private readonly MainViewModel _main;

        public KeeperSession(MainViewModel main)
        {
            _main = main;
        }

        public bool IsOpen => _main._keeper?.IsOpen == true;

        public string? UserName => _main._keeper?.UserName;

        public bool DeviceKnown => File.Exists(AppPaths.KeeperDeviceFile);

        public Task<bool> SignInAsync(string email, string server) => Task.FromResult(_main.EnsureKeeperOpen(email, server));

        public async Task SignOutAsync()
        {
            if (_main._keeper is { } client)
            {
                await client.LogoutAsync();
            }

            _main.OnPropertyChanged(nameof(KeeperToolTip));
        }

        public void ForgetDevice()
        {
            _main._keeper?.Dispose();
            _main._keeper = null;
            KeeperDeviceStore().Delete();
            _main.OnPropertyChanged(nameof(KeeperToolTip));
        }

        public async Task<KeePassTree?> ListAsync(string email, string server)
        {
            if (!_main.EnsureKeeperOpen(email, server))
            {
                return null;
            }

            return await _main.KeeperTreeAsync(refresh: true);
        }
    }
}

/// <summary>The Keeper vault as Paramètres &gt; Keeper uses it.</summary>
public interface IKeeperSession
{
    bool IsOpen { get; }

    /// <summary>E-mail of the open session.</summary>
    string? UserName { get; }

    /// <summary>This computer was approved by Keeper before (its key is kept).</summary>
    bool DeviceKnown { get; }

    /// <summary>"Se connecter": the SSO window; false = cancelled or failed.</summary>
    Task<bool> SignInAsync(string email, string server);

    Task SignOutAsync();

    /// <summary>"Oublier cet appareil": the device key is deleted, Keeper will ask to approve it again.</summary>
    void ForgetDevice();

    /// <summary>Folders and records of the vault (signs in first when needed); null = cancelled.</summary>
    Task<KeePassTree?> ListAsync(string email, string server);
}
