namespace Adm.Core.Models;

/// <summary>Root object of the per-user data file.</summary>
public sealed class DataFile
{
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;

    /// <summary>Id of this entries file (base=… in the journal), given at the first load.</summary>
    public Guid Id { get; set; }

    public List<Entry> Entries { get; set; } = new();

    public List<EntryTemplate> Templates { get; set; } = new();

    /// <summary>User variables (Paramètres &gt; Variables), usable as $NAME$ in every entry.</summary>
    public List<UserVariable> Variables { get; set; } = new();

    /// <summary>Last connections, newest first (home page and "Recent").</summary>
    public List<HistoryItem> History { get; set; } = new();

    public const int MaxHistory = 500;

    /// <summary>The history for display: only the most recent connection of each entry, newest first.</summary>
    public IEnumerable<HistoryItem> LatestHistory() => History.DistinctBy(h => h.EntryId);

    /// <summary>History lines started since <paramref name="since"/> (all when null), latest per entry.</summary>
    public IEnumerable<HistoryItem> LatestHistory(DateTimeOffset? since) =>
        LatestHistory().Where(h => since is null || h.Started >= since);

    /// <summary>Removes every line of an entry ("Retirer de l'historique").</summary>
    public int RemoveHistory(Guid entryId) => History.RemoveAll(h => h.EntryId == entryId);

    /// <summary>
    /// Favorites in their display order: the ones placed by drag and drop first, then folders,
    /// then by name.
    /// </summary>
    public IReadOnlyList<Entry> OrderedFavorites() =>
        Entries.Where(e => e.IsFavorite)
            .OrderBy(e => e.FavoriteOrder ?? int.MaxValue)
            .ThenBy(e => e is FolderEntry ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Puts favorite <paramref name="moved"/> at the place of <paramref name="target"/> and numbers them all again.</summary>
    public void MoveFavorite(Guid moved, Guid target)
    {
        var list = OrderedFavorites().ToList();
        var from = list.FindIndex(e => e.Id == moved);
        var to = list.FindIndex(e => e.Id == target);
        if (from < 0 || to < 0 || from == to)
        {
            return;
        }

        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        for (var i = 0; i < list.Count; i++)
        {
            list[i].FavoriteOrder = i;
        }
    }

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
