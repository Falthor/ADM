using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Serialization;

namespace Adm.Core.KeePass;

public sealed class KeePassException : Exception
{
    public KeePassException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>
/// The user's own .kdbx, opened read-only with the master password for the
/// lifetime of the application session.
/// </summary>
public sealed class KeePassVault : IDisposable
{
    private readonly PwDatabase _database;

    private KeePassVault(PwDatabase database, string path)
    {
        _database = database;
        Path = path;
    }

    public string Path { get; }

    public static KeePassVault Open(string path, string masterPassword)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new KeePassException($"Fichier KeePass introuvable : {path}. Vérifie le chemin dans les paramètres.");
        }

        var key = new CompositeKey();
        key.AddUserKey(new KcpPassword(masterPassword));

        var database = new PwDatabase();
        try
        {
            database.Open(IOConnectionInfo.FromPath(path), key, null);
        }
        catch (InvalidCompositeKeyException ex)
        {
            throw new KeePassException("Mot de passe maître incorrect.", ex);
        }
        catch (Exception ex) when (ex is not KeePassException)
        {
            throw new KeePassException($"Impossible d'ouvrir {path} : {ex.Message}", ex);
        }

        return new KeePassVault(database, path);
    }

    /// <summary>
    /// Finds an entry by its path "Group\Sub\Title" (root group name optional),
    /// or by its UUID in hex when <paramref name="uuidHex"/> is given.
    /// </summary>
    public PsmCredential GetCredential(string entryPath, string uuidHex = "")
    {
        var entry = FindByUuid(uuidHex) ?? FindByPath(entryPath)
            ?? throw new KeePassException($"Entrée KeePass « {entryPath} » introuvable dans {Path}.");

        return new PsmCredential(
            entry.Strings.ReadSafe(PwDefs.UserNameField),
            entry.Strings.ReadSafe(PwDefs.PasswordField));
    }

    /// <summary>All entry paths, for picking an entry in the UI.</summary>
    public IReadOnlyList<string> ListEntryPaths() =>
        _database.RootGroup.GetEntries(true)
            .Select(BuildPath)
            .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    public void Dispose() => _database.Close();

    private PwEntry? FindByUuid(string uuidHex)
    {
        if (string.IsNullOrWhiteSpace(uuidHex))
        {
            return null;
        }

        try
        {
            var uuid = new PwUuid(Convert.FromHexString(uuidHex));
            return _database.RootGroup.FindEntry(uuid, true);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private PwEntry? FindByPath(string entryPath)
    {
        var segments = entryPath.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        var root = _database.RootGroup;
        if (segments.Length > 1 && string.Equals(segments[0], root.Name, StringComparison.CurrentCultureIgnoreCase)
            && root.Groups.All(g => !string.Equals(g.Name, segments[0], StringComparison.CurrentCultureIgnoreCase)))
        {
            segments = segments[1..];
        }

        var group = root;
        foreach (var name in segments[..^1])
        {
            group = group.Groups.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase));
            if (group is null)
            {
                return null;
            }
        }

        var title = segments[^1];
        var candidates = segments.Length == 1 ? group.GetEntries(true) : group.Entries;
        return candidates.FirstOrDefault(e =>
            string.Equals(e.Strings.ReadSafe(PwDefs.TitleField), title, StringComparison.CurrentCultureIgnoreCase));
    }

    private string BuildPath(PwEntry entry)
    {
        var names = new Stack<string>();
        names.Push(entry.Strings.ReadSafe(PwDefs.TitleField));
        for (var g = entry.ParentGroup; g is not null && g != _database.RootGroup; g = g.ParentGroup)
        {
            names.Push(g.Name);
        }

        return string.Join("\\", names);
    }
}
