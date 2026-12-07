namespace Adm.Core.Models;

/// <summary>Root object of the per-user data file.</summary>
public sealed class DataFile
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    public List<Entry> Entries { get; set; } = new();

    public List<EntryTemplate> Templates { get; set; } = new();

    /// <summary>User variables (Paramètres &gt; Variables), usable as $NAME$ in every entry.</summary>
    public List<UserVariable> Variables { get; set; } = new();

    /// <summary>Moves variables that earlier builds kept on folders into <see cref="Variables"/>. The first value of a name wins.</summary>
    public void MigrateFolderVariables()
    {
        foreach (var folder in Entries.OfType<FolderEntry>().Where(f => f.LegacyVariables is not null))
        {
            foreach (var (name, value) in folder.LegacyVariables!)
            {
                if (!Variables.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)))
                {
                    Variables.Add(new UserVariable { Name = name, Value = value });
                }
            }

            folder.LegacyVariables = null;
        }
    }
}
