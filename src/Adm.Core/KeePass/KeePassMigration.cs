using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.Core.KeePass;

/// <summary>
/// Earlier builds had one .kdbx (KeePassPath) and stored KeePass entries directly in platforms,
/// RDP entries and folders. They now go through bases and "Identifiants": moved once, at start-up.
/// </summary>
public static class KeePassMigration
{
    /// <summary>Moves the old settings. Returns what changed (to save).</summary>
    public static (bool Settings, bool Data) Migrate(UserSettings settings, DataFile data, IReadOnlyList<Platform> platforms)
    {
        var settingsChanged = false;
        var dataChanged = false;
        KeePassDatabase? main = null;

        KeePassDatabase Main()
        {
            if (main is not null)
            {
                return main;
            }

            main = settings.KeePassDatabases.FirstOrDefault();
            if (main is null)
            {
                // Entries were linked but no path is known: the base is created empty, its path
                // is asked at the first connection (or set in Paramètres > KeePass).
                main = new KeePassDatabase { Name = Loc.T("KpBase_DefaultName") };
                settings.KeePassDatabases.Add(main);
            }

            settingsChanged = true;
            return main;
        }

        if (!string.IsNullOrWhiteSpace(settings.KeePassPath))
        {
            main = settings.EnsureDatabase(settings.KeePassPath);
            settings.KeePassPath = string.Empty;
            settingsChanged = true;
        }

        foreach (var (platformId, entry) in settings.PlatformCredentials.ToList())
        {
            var name = platforms.FirstOrDefault(p => string.Equals(p.Id, platformId, StringComparison.OrdinalIgnoreCase))?.Name;
            var credential = settings.EnsureEntryCredential(Main(), entry, name is null ? null : Loc.F("KpCred_PsmName", name));
            settings.PlatformKeePassCredentials[platformId] = credential.Id;
        }

        if (settings.PlatformCredentials.Count > 0)
        {
            settings.PlatformCredentials.Clear();
            settingsChanged = true;
        }

        if (settings.PlatformKeePassPrompt.Count > 0)
        {
            var database = Main();
            var list = settings.KeePassCredentials.FirstOrDefault(c => c.DatabaseId == database.Id && c.Mode == KeePassCredentialMode.List && c.GroupPath.Length == 0);
            if (list is null)
            {
                list = new KeePassCredential
                {
                    DatabaseId = database.Id,
                    Name = settings.UniqueCredentialName(database.Id, Loc.F("KpCred_ListName", database.Name)),
                    Mode = KeePassCredentialMode.List,
                };
                settings.KeePassCredentials.Add(list);
            }

            foreach (var platformId in settings.PlatformKeePassPrompt)
            {
                settings.PlatformKeePassCredentials[platformId] = list.Id;
            }

            settings.PlatformKeePassPrompt.Clear();
            settingsChanged = true;
        }

        foreach (var credentials in data.Entries.Select(CredentialsOf).Where(c => c is not null))
        {
            if (credentials!.KeePassEntry is { } entry)
            {
                if (credentials.KeePassCredentialId is null)
                {
                    credentials.KeePassCredentialId = settings.EnsureEntryCredential(Main(), entry).Id;
                }

                credentials.KeePassEntry = null;
                dataChanged = true;
            }
        }

        return (settingsChanged, dataChanged);
    }

    private static CredentialSettings? CredentialsOf(Entry entry) => entry switch
    {
        RdpEntry rdp => rdp.Credentials,
        FolderEntry folder => folder.Credentials,
        _ => null,
    };

    /// <summary>How many connections and platforms use these Identifiants ("24 connexions").</summary>
    public static int UseCount(KeePassCredential credential, UserSettings settings, DataFile data) =>
        data.Entries.Count(e => e switch
        {
            RdpEntry r => r.Credentials.Mode == CredentialMode.KeePass && r.Credentials.KeePassCredentialId == credential.Id,
            FolderEntry f => f.Credentials is { Mode: CredentialMode.KeePass } c && c.KeePassCredentialId == credential.Id,
            ConnectionEntry c => c.PsmCredentialId == credential.Id,
            _ => false,
        });

    /// <summary>Platforms whose PSM login comes from these Identifiants.</summary>
    public static IReadOnlyList<string> PlatformsUsing(KeePassCredential credential, UserSettings settings) =>
        settings.PlatformKeePassCredentials.Where(p => p.Value == credential.Id).Select(p => p.Key).ToList();
}
