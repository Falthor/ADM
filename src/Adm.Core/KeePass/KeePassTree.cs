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

    /// <summary>Paths of every group under the databases ("Groupe\Sous-groupe"), sorted.</summary>
    public IReadOnlyList<string> GroupPaths()
    {
        var byId = Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        return Groups.Where(g => g.ParentId.Length > 0).Select(g => GroupPath(g, byId)).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .OrderBy(p => p, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static string GroupPath(KeePassGroupInfo group, Dictionary<string, KeePassGroupInfo> byId)
    {
        var names = new List<string>();
        for (var g = group; g is not null && g.ParentId.Length > 0; g = byId.GetValueOrDefault(g.ParentId))
        {
            names.Insert(0, g.Name);
        }

        return string.Join("\\", names);
    }

    /// <summary>
    /// Only the group at <paramref name="groupPath"/> (and below), shown as the root; the whole tree
    /// when empty or not found.
    /// </summary>
    public KeePassTree Subtree(string? groupPath)
    {
        if (string.IsNullOrWhiteSpace(groupPath))
        {
            return this;
        }

        var byId = Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        var wanted = groupPath.Trim().Replace('/', '\\').Trim('\\');
        var root = Groups.FirstOrDefault(g => g.ParentId.Length > 0 && string.Equals(GroupPath(g, byId), wanted, StringComparison.CurrentCultureIgnoreCase));
        if (root is null)
        {
            return this;
        }

        var keep = new HashSet<string>(StringComparer.Ordinal) { root.Id };
        bool added;
        do
        {
            added = false;
            foreach (var g in Groups.Where(g => !keep.Contains(g.Id) && keep.Contains(g.ParentId)))
            {
                keep.Add(g.Id);
                added = true;
            }
        }
        while (added);

        var groups = Groups.Where(g => keep.Contains(g.Id))
            .Select(g => g.Id == root.Id ? g with { ParentId = string.Empty, Name = wanted } : g)
            .ToList();
        return new KeePassTree(groups, Entries.Where(e => keep.Contains(e.GroupId)).ToList());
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
