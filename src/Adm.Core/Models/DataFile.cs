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

    /// <summary>Last connections, newest first (home page and "Recent").</summary>
    public List<HistoryItem> History { get; set; } = new();

    public const int MaxHistory = 50;

    /// <summary>The history for display: only the most recent connection of each entry, newest first.</summary>
    public IEnumerable<HistoryItem> LatestHistory() => History.DistinctBy(h => h.EntryId);

    /// <summary>Records a connection that starts now and returns its line, to close it later.</summary>
    public HistoryItem AddHistory(SessionEntry entry, string account, DateTimeOffset started)
    {
        var item = new HistoryItem { EntryId = entry.Id, Name = entry.Name, Account = account, Started = started };
        History.Insert(0, item);
        if (History.Count > MaxHistory)
        {
            History.RemoveRange(MaxHistory, History.Count - MaxHistory);
        }

        return item;
    }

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
