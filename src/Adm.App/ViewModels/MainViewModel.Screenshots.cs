using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Helpers of the README screenshots (ADM.exe --screenshots, demo data only, see ScreenshotRunner).</summary>
public sealed partial class MainViewModel
{
    /// <summary>After the demo import: a few past connections, every folder open, the import tab closed, Home shown.</summary>
    internal void PrepareScreenshots()
    {
        foreach (var tab in Tabs.OfType<ImportTabViewModel>().ToList())
        {
            CloseTab(tab);
        }

        var now = DateTimeOffset.Now;
        var minutes = new[] { 6, 35, 80, 190, 1500, 1620, 3000 };
        var sessions = _workspace.Data.Entries.OfType<SessionEntry>().Where(e => e.IsFavorite || e.Name.StartsWith("PAR-", StringComparison.Ordinal)).Take(minutes.Length).ToList();
        for (var i = sessions.Count - 1; i >= 0; i--)
        {
            var started = now.AddMinutes(-minutes[i]);
            var item = _workspace.Data.AddHistory(sessions[i], sessions[i] is ConnectionEntry { Protocol: ConnectionProtocol.Ssh } ? "lin_ops" : "ZZADM001", started);
            item.Ended = started.AddMinutes(4 + (i * 7));
        }

        foreach (var folder in _workspace.Data.Entries.OfType<FolderEntry>())
        {
            _expanded.Add(folder.Id);
        }

        SaveAndRefresh(SelectByName("PAR-SQL01"));
        RefreshHome();
        ShowHome();
    }

    /// <summary>Selects the demo entry called <paramref name="name"/> in the tree.</summary>
    internal Guid? SelectByName(string name)
    {
        var entry = _workspace.Data.Entries.FirstOrDefault(e => string.Equals(e.Name, name, StringComparison.Ordinal));
        if (entry is not null)
        {
            SelectInTree(entry.Id);
            if (Find(Tree, entry.Id) is { } item)
            {
                SelectedItem = item;
                SelectOnly(item);
            }
        }

        return entry?.Id;
    }
}
