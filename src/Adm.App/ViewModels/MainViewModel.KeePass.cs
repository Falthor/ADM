using System.IO;
using Adm.App.Infrastructure;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>KeePass bases and "Identifiants": reading a login at connection time.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// Moves the single .kdbx and the KeePass entries of earlier builds into bases and Identifiants.
    /// The data file is saved here; true when the settings changed (saved too when <paramref name="save"/>).
    /// </summary>
    private bool MigrateKeePass(bool save)
    {
        var (settingsChanged, dataChanged) = KeePassMigration.Migrate(_settings, _workspace.Data, _workspace.ItConfig.Platforms);
        if (dataChanged)
        {
            SaveQuietly();
        }

        if (settingsChanged && save)
        {
            SaveSettingsQuietly();
        }

        return settingsChanged;
    }

    private void SaveSettingsQuietly()
    {
        try
        {
            _settingsStore.Save(_settings);
        }
        catch (IOException)
        {
            // Saved again with the next change.
        }
    }

    /// <summary>Identifiants for the dropdowns: grouped by base, in the order of Paramètres &gt; KeePass.</summary>
    internal IReadOnlyList<KeePassCredentialChoice> CredentialChoices() => KeePassCredentialChoice.From(_settings);

    /// <summary>
    /// Login of Identifiants: the entry itself, one of the selection (asked in ADM, last used
    /// first) or one of the base's list. KeePass asks its master password itself. Null = cancelled
    /// or error (already shown).
    /// </summary>
    internal async Task<BridgeEntry?> ReadCredentialAsync(string? credentialId, string forName)
    {
        if (_settings.FindKeeperCredential(credentialId) is { } keeper)
        {
            return await ReadKeeperCredentialAsync(keeper, forName);
        }

        var credential = _settings.FindCredential(credentialId);
        if (credential is null)
        {
            AdmLog.Warn(LogCategory.KeePass, $"Identifiant {credentialId} introuvable dans Paramètres › KeePass.");
            _dialogs.ShowError(Loc.T("KpCred_NotFound"));
            return null;
        }

        var database = _settings.DatabaseOf(credential);
        if (database is null)
        {
            AdmLog.Warn(LogCategory.KeePass, $"Identifiant {credential.Id} : sa base KeePass n'existe plus dans les paramètres.");
            _dialogs.ShowError(Loc.F("KpCred_NoBase", credential.Name));
            return null;
        }

        if (!EnsureDatabasePath(database))
        {
            return null;
        }

        string? uuid;
        switch (credential.Mode)
        {
            case KeePassCredentialMode.Selection when credential.Entries.Count > 1:
                uuid = _dialogs.ChooseKeePassAccount(credential, database.Name, forName)?.Uuid;
                if (uuid is null)
                {
                    return null;
                }

                break;
            case KeePassCredentialMode.List:
                var tree = await RunKeePassAsync(database, Loc.T("Main_PickInKeePass"), bridge => bridge.ListAsync());
                if (tree is null)
                {
                    return null;
                }

                uuid = _dialogs.PickKeePassEntry(
                    tree.Subtree(credential.GroupPath),
                    forName,
                    database.Path,
                    async () => (await RunKeePassAsync(database, Loc.T("Main_PickInKeePass"), bridge => bridge.ListAsync()))?.Subtree(credential.GroupPath),
                    credential.LastUsedUuid)?.Uuid;
                if (uuid is null)
                {
                    return null;
                }

                break;
            default:
                uuid = credential.Entries.FirstOrDefault()?.Uuid;
                if (uuid is null)
                {
                    AdmLog.Warn(LogCategory.KeePass, $"Identifiant {credential.Id} : aucune entrée KeePass choisie.");
                    _dialogs.ShowError(Loc.F("KpCred_Empty", credential.Name));
                    return null;
                }

                break;
        }

        var read = await RunKeePassAsync(database, Loc.T("Main_WaitingKeePass"), bridge => bridge.GetAsync(uuid));
        if (read is not null && credential.Mode != KeePassCredentialMode.Entry
            && !string.Equals(credential.LastUsedUuid, read.UuidHex, StringComparison.OrdinalIgnoreCase))
        {
            credential.LastUsedUuid = read.UuidHex;
            SaveSettingsQuietly();
        }

        return read;
    }

    /// <summary>
    /// A base needs its .kdbx on this computer: asked when empty (then kept), explained when the
    /// file is not there (wrong path for this user, share not reachable).
    /// </summary>
    private bool EnsureDatabasePath(KeePassDatabase database)
    {
        if (string.IsNullOrWhiteSpace(database.Path))
        {
            if (_dialogs.AskKdbxPath() is not { } kdbx)
            {
                return false;
            }

            database.Path = kdbx;
            SaveSettingsQuietly();
            OnPropertyChanged(nameof(KeePassToolTip));
        }

        if (!File.Exists(database.Path))
        {
            AdmLog.Error(LogCategory.KeePass, $"Base KeePass {database.Id} introuvable (fichier .kdbx absent ou inaccessible).");
            _dialogs.ShowError(Loc.F("KpBase_Missing", database.Name, database.Path));
            return false;
        }

        return true;
    }

    /// <summary>Used by Paramètres &gt; KeePass, with the base being edited.</summary>
    private Task<KeePassTree?> ListBaseAsync(KeePassDatabase database)
    {
        if (string.IsNullOrWhiteSpace(database.Path) || !File.Exists(database.Path))
        {
            AdmLog.Error(LogCategory.KeePass, $"Base KeePass {database.Id} introuvable (fichier .kdbx absent ou inaccessible).");
            _dialogs.ShowError(Loc.F("KpBase_Missing", database.Name, database.Path));
            return Task.FromResult<KeePassTree?>(null);
        }

        return RunKeePassAsync(database, Loc.T("Main_PickInKeePass"), bridge => bridge.ListAsync());
    }

    private async Task<T?> RunKeePassAsync<T>(KeePassDatabase database, string status, Func<KeePassBridgeClient, Task<T>> action)
        where T : class
    {
        var exe = KeePassLocator.FindExe(_settings.KeePassExePath);
        IsBusy = true;
        Status = status;
        try
        {
            var found = string.IsNullOrEmpty(exe) ? "KeePass introuvable" : "KeePass trouvé";
            AdmLog.Debug(LogCategory.KeePass, $"Appel du pont KeePass (base {database.Id}, {found}).");
            var result = await action(new KeePassBridgeClient(exe, database.Path));
            AdmLog.Info(LogCategory.KeePass, $"Base KeePass {database.Id} lue.");
            _keePassReadAt = DateTime.Now;
            KeePassState = KeePassState.Unlocked;
            return result;
        }
        catch (KeePassCancelledException)
        {
            // Cancelled in KeePass (master password or list): the action stops, no message.
            AdmLog.Info(LogCategory.KeePass, $"Lecture de la base KeePass {database.Id} annulée dans KeePass.");
            return null;
        }
        catch (KeePassException ex)
        {
            KeePassState = KeePassState.Unavailable;
            AdmLog.Error(LogCategory.KeePass, $"Pont KeePass en échec (base {database.Id}).", ex);
            _dialogs.ShowError(ex.Message);
            return null;
        }
        finally
        {
            IsBusy = false;
            Status = string.Empty;
        }
    }

    /// <summary>"Gérer…" next to an Identifiants dropdown: Paramètres &gt; KeePass on those Identifiants.</summary>
    internal void ManageCredentials(string? credentialId) =>
        EditSettings(credentialId is null ? "KeePass" : "KeePass:" + credentialId);

    private sealed class KeePassAccess : IKeePassAccess
    {
        private readonly MainViewModel _main;

        public KeePassAccess(MainViewModel main)
        {
            _main = main;
        }

        public IReadOnlyList<KeePassCredentialChoice> Choices() => _main.CredentialChoices();

        public void Manage(string? credentialId) => _main.ManageCredentials(credentialId);

        public Task<BridgeEntry?> ReadAsync(string credentialId, string forName) => _main.ReadCredentialAsync(credentialId, forName);

        public string? NameOf(string? credentialId) => _main._settings.FindAnyCredential(credentialId)?.Name;
    }
}

/// <summary>An Identifiants line of a dropdown: name, base (group header) and mode.</summary>
public sealed record KeePassCredentialChoice(string? Id, string Name, string DatabaseName, string ModeLabel, bool IsKeeper = false)
{
    public override string ToString() => Name;

    public bool IsNone => Id is null;

    public static string LabelOf(KeePassCredential credential) => credential.Mode switch
    {
        KeePassCredentialMode.Selection => Loc.F("KpMode_SelectionShort", credential.Entries.Count),
        KeePassCredentialMode.List => Loc.T("KpMode_ListShort"),
        _ => Loc.T("KpMode_EntryShort"),
    };

    /// <summary>A view grouped by base, for a ComboBox with the "KeePassGroupHeader" group style.</summary>
    public static System.ComponentModel.ICollectionView Grouped(IEnumerable<KeePassCredentialChoice> choices)
    {
        var view = new System.Windows.Data.ListCollectionView(choices.ToList());
        view.GroupDescriptions.Add(new System.Windows.Data.PropertyGroupDescription(nameof(DatabaseName)));
        return view;
    }

    public static List<KeePassCredentialChoice> From(UserSettings settings)
    {
        var list = new List<KeePassCredentialChoice>();
        foreach (var database in settings.KeePassDatabases)
        {
            foreach (var credential in settings.KeePassCredentials.Where(c => c.DatabaseId == database.Id))
            {
                list.Add(new KeePassCredentialChoice(credential.Id, credential.Name, database.Name, LabelOf(credential)));
            }
        }

        return list;
    }
}
