namespace Adm.Core.Models;

/// <summary>Root object of the per-user entries file.</summary>
public sealed class DataFile
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public List<Entry> Entries { get; set; } = new();
}
