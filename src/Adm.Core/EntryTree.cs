using Adm.Core.Models;

namespace Adm.Core;

/// <summary>Folder node built from the flat entry list (folders are implied by <see cref="Entry.Folder"/>).</summary>
public sealed class FolderNode
{
    public FolderNode(string name, string path)
    {
        Name = name;
        Path = path;
    }

    public string Name { get; }

    public string Path { get; }

    public List<FolderNode> Folders { get; } = new();

    public List<Entry> Entries { get; } = new();

    public static FolderNode Build(IEnumerable<Entry> entries, string filter = "")
    {
        var root = new FolderNode(string.Empty, string.Empty);
        foreach (var entry in entries.Where(e => Matches(e, filter)).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            root.GetOrCreate(entry.Folder).Entries.Add(entry);
        }

        root.Sort();
        return root;
    }

    private static bool Matches(Entry entry, string filter)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return true;
        }

        bool Has(string? s) => s?.Contains(filter, StringComparison.CurrentCultureIgnoreCase) == true;
        return Has(entry.Name) || Has(entry.Folder) || Has(entry.Description)
            || (entry is PsmConnectionEntry c && (Has(c.TargetAddress) || Has(c.TargetAccount)))
            || (entry is PsmServerEntry s && Has(s.Host));
    }

    private FolderNode GetOrCreate(string folderPath)
    {
        var node = this;
        foreach (var segment in folderPath.Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var child = node.Folders.FirstOrDefault(f => string.Equals(f.Name, segment, StringComparison.CurrentCultureIgnoreCase));
            if (child is null)
            {
                child = new FolderNode(segment, node.Path.Length == 0 ? segment : node.Path + "\\" + segment);
                node.Folders.Add(child);
            }

            node = child;
        }

        return node;
    }

    private void Sort()
    {
        Folders.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
        foreach (var folder in Folders)
        {
            folder.Sort();
        }
    }
}
