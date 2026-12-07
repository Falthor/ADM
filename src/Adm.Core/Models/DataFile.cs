namespace Adm.Core.Models;

/// <summary>Root object of the per-user data file.</summary>
public sealed class DataFile
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    public List<Entry> Entries { get; set; } = new();

    public List<EntryTemplate> Templates { get; set; } = new();

    /// <summary>User variables (Paramètres &gt; Variables), usable everywhere; a folder can redefine one.</summary>
    public List<UserVariable> Variables { get; set; } = new();
}
