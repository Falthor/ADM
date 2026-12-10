using Adm.Core.KeePass;

namespace Adm.Core.Keeper;

/// <summary>A Keeper folder: its UID, the UID of its parent ("" under "Mon coffre") and its name.</summary>
public sealed record KeeperFolderInfo(string Uid, string ParentUid, string Name);

/// <summary>A Keeper record as listed for the user to choose: never its password.</summary>
public sealed record KeeperRecordInfo(string Uid, string Title, string Login, IReadOnlyList<string> FolderUids);

/// <summary>
/// The Keeper vault shown with ADM's KeePass tools (picker, groups of "Toute la liste"): one root
/// "Mon coffre", the Keeper folders as groups, the records as entries. A record that is in several
/// folders is listed in each one.
/// </summary>
public static class KeeperVaultTree
{
    /// <summary>Id of the root group ("Mon coffre").</summary>
    public const string RootId = "keeper-root";

    public static KeePassTree Build(string rootName, IEnumerable<KeeperFolderInfo> folders, IEnumerable<KeeperRecordInfo> records)
    {
        var groups = new List<KeePassGroupInfo> { new(RootId, string.Empty, rootName) };
        var known = new HashSet<string>(StringComparer.Ordinal);
        var folderList = folders.Where(f => !string.IsNullOrEmpty(f.Uid)).ToList();
        foreach (var folder in folderList)
        {
            known.Add(folder.Uid);
        }

        foreach (var folder in folderList)
        {
            var parent = folder.ParentUid.Length > 0 && known.Contains(folder.ParentUid) ? folder.ParentUid : RootId;
            groups.Add(new KeePassGroupInfo(folder.Uid, parent, folder.Name));
        }

        var entries = new List<KeePassEntryInfo>();
        foreach (var record in records)
        {
            var places = record.FolderUids.Where(known.Contains).Distinct(StringComparer.Ordinal).ToList();
            if (places.Count == 0)
            {
                places.Add(RootId);
            }

            foreach (var folder in places)
            {
                entries.Add(new KeePassEntryInfo(record.Uid, folder, record.Title, record.Login));
            }
        }

        return new KeePassTree(groups, entries);
    }
}
