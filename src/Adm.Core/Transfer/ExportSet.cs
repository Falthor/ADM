using Adm.Core.Models;

namespace Adm.Core.Transfer;

/// <summary>What the user exports: everything, a folder (with or without its sub-folders) or one entry.</summary>
public enum ExportScope
{
    All,
    Folder,
    Entry,
}

/// <summary>Entries chosen for an export, parents before children.</summary>
public sealed class ExportSet
{
    private ExportSet(List<Entry> entries, Guid? topParentId)
    {
        Entries = entries;
        TopParentId = topParentId;
    }

    public List<Entry> Entries { get; }

    /// <summary>Parent of the exported top items: paths in the file start below it.</summary>
    public Guid? TopParentId { get; }

    public int SessionCount => Entries.Count(e => e is SessionEntry);

    public int FolderCount => Entries.Count(e => e is FolderEntry);

    public static ExportSet Collect(Workspace workspace, ExportScope scope, Guid? id, bool withSubFolders)
    {
        var all = workspace.Data.Entries;
        switch (scope)
        {
            case ExportScope.Entry when workspace.Find(id) is SessionEntry session:
                return new ExportSet(new List<Entry> { session }, session.ParentId);
            case ExportScope.Folder when workspace.Find(id) is FolderEntry folder:
                var list = new List<Entry> { folder };
                if (withSubFolders)
                {
                    list.AddRange(workspace.Descendants(folder.Id));
                }
                else
                {
                    list.AddRange(all.Where(e => e.ParentId == folder.Id && e is SessionEntry));
                }

                return new ExportSet(list, folder.ParentId);
            default:
                var ordered = new List<Entry>();
                foreach (var top in all.Where(e => e.ParentId is null || workspace.Find(e.ParentId) is null))
                {
                    ordered.Add(top);
                    if (top is FolderEntry f)
                    {
                        ordered.AddRange(workspace.Descendants(f.Id));
                    }
                }

                return new ExportSet(ordered.Distinct().ToList(), null);
        }
    }

    /// <summary>Path of each exported folder ("Production\Windows"), counted from <see cref="TopParentId"/>.</summary>
    public Dictionary<Guid, string> Paths(Workspace workspace)
    {
        var paths = new Dictionary<Guid, string>();
        foreach (var folder in Entries.OfType<FolderEntry>())
        {
            var names = new List<string> { folder.Name };
            foreach (var ancestor in workspace.Ancestors(folder.ParentId))
            {
                if (ancestor.Id == TopParentId)
                {
                    break;
                }

                names.Insert(0, ancestor.Name);
            }

            paths[folder.Id] = string.Join('\\', names);
        }

        return paths;
    }
}
