namespace Adm.Core.KeePass;

/// <summary>A KeePass group; <see cref="ParentId"/> is empty for a database (its root group).</summary>
public sealed record KeePassGroupInfo(string Id, string ParentId, string Name);

/// <summary>A KeePass entry as listed for the user to choose: never its password.</summary>
public sealed record KeePassEntryInfo(string Uuid, string GroupId, string Title, string UserName);

/// <summary>The open KeePass databases, as sent by the plugin (LIST).</summary>
public sealed class KeePassTree
{
    public KeePassTree(IReadOnlyList<KeePassGroupInfo> groups, IReadOnlyList<KeePassEntryInfo> entries)
    {
        Groups = groups;
        Entries = entries;
    }

    public IReadOnlyList<KeePassGroupInfo> Groups { get; }

    public IReadOnlyList<KeePassEntryInfo> Entries { get; }

    public IEnumerable<KeePassGroupInfo> Databases => Groups.Where(g => g.ParentId.Length == 0);

    public IEnumerable<KeePassGroupInfo> ChildGroups(string groupId) =>
        Groups.Where(g => g.ParentId == groupId).OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase);

    public IEnumerable<KeePassEntryInfo> EntriesOf(string groupId) =>
        Entries.Where(e => e.GroupId == groupId).OrderBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase);

    /// <summary>"Groupe\Sous-groupe\Titre" without the database, like the plugin's GET answer.</summary>
    public string PathOf(KeePassEntryInfo entry)
    {
        var names = new List<string> { entry.Title };
        var byId = Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        for (var id = entry.GroupId; byId.TryGetValue(id, out var group) && group.ParentId.Length > 0; id = group.ParentId)
        {
            names.Insert(0, group.Name);
        }

        return string.Join("\\", names);
    }

    public static KeePassTree FromRecords(IEnumerable<string[]> records)
    {
        var groups = new List<KeePassGroupInfo>();
        var entries = new List<KeePassEntryInfo>();
        foreach (var r in records)
        {
            if (r.Length == 4 && r[0] == BridgeProtocol.GroupRecord)
            {
                groups.Add(new KeePassGroupInfo(r[1], r[2], r[3]));
            }
            else if (r.Length == 5 && r[0] == BridgeProtocol.EntryRecord)
            {
                entries.Add(new KeePassEntryInfo(r[1], r[2], r[3], r[4]));
            }
        }

        return new KeePassTree(groups, entries);
    }
}
