namespace Adm.Core.Models;

/// <summary>
/// A KeePass database (.kdbx) of the user (Paramètres &gt; KeePass): a short name and the user's
/// own path. Personal: several users can share a tree of servers, never their bases.
/// </summary>
public sealed class KeePassDatabase
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Short name shown everywhere ("Équipe AD").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Path of the .kdbx on this user's computer (local, network share, UNC).</summary>
    public string Path { get; set; } = string.Empty;

    public KeePassDatabase Clone() => (KeePassDatabase)MemberwiseClone();

    /// <summary>Same file: paths compared without case, "/" and "\" alike, no trailing separator.</summary>
    public static bool SamePath(string? a, string? b) =>
        string.Equals(NormalizePath(a), NormalizePath(b), StringComparison.OrdinalIgnoreCase);

    public static string NormalizePath(string? path) =>
        (path ?? string.Empty).Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');

    /// <summary>Name proposed for a new base: the file name without ".kdbx".</summary>
    public static string NameFromPath(string path)
    {
        var file = NormalizePath(path);
        file = file[(file.LastIndexOf('\\') + 1)..];
        return file.EndsWith(".kdbx", StringComparison.OrdinalIgnoreCase) ? file[..^5] : file;
    }
}

/// <summary>How "Identifiants" find the KeePass entry at connection time.</summary>
public enum KeePassCredentialMode
{
    /// <summary>"Entrée précise": one entry (UUID), read without asking.</summary>
    Entry,

    /// <summary>"Sélection": a few ticked entries; ADM asks which one, the last used first.</summary>
    Selection,

    /// <summary>"Toute la liste": the KeePass list of the base (or of one group) at each connection.</summary>
    List,
}

/// <summary>
/// "Identifiants" (Paramètres &gt; KeePass): a way to take a login in one KeePass base. Used by
/// direct RDP entries and folders (RDP login), by platforms and PSM entries (PSM login).
/// </summary>
public sealed class KeePassCredential
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string DatabaseId { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public KeePassCredentialMode Mode { get; set; } = KeePassCredentialMode.Entry;

    /// <summary>The entry (mode Entry) or the ticked entries (mode Selection).</summary>
    public List<KeePassEntryRef> Entries { get; set; } = new();

    /// <summary>Mode List: only this group ("Groupe\Sous-groupe"); empty = the whole base.</summary>
    public string GroupPath { get; set; } = string.Empty;

    /// <summary>UUID of the entry used last (mode Selection: offered first).</summary>
    public string? LastUsedUuid { get; set; }

    public KeePassCredential Clone() => new()
    {
        Id = Id,
        DatabaseId = DatabaseId,
        Name = Name,
        Mode = Mode,
        Entries = new List<KeePassEntryRef>(Entries),
        GroupPath = GroupPath,
        LastUsedUuid = LastUsedUuid,
    };

    /// <summary>Entries of mode Selection in the order offered: the last used first.</summary>
    public IReadOnlyList<KeePassEntryRef> OrderedEntries() =>
        Entries.OrderBy(e => string.Equals(e.Uuid, LastUsedUuid, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToList();

    /// <summary>Can be used: mode Entry needs its entry, Selection at least one.</summary>
    public bool IsComplete => Mode switch
    {
        KeePassCredentialMode.Entry => Entries.Count > 0,
        KeePassCredentialMode.Selection => Entries.Count > 0,
        _ => true,
    };
}
