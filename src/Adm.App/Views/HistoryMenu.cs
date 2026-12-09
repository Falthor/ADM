using System.Windows;
using System.Windows.Controls;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>Right-click menu of a history line (home page and rail "Récents").</summary>
internal static class HistoryMenu
{
    public static ContextMenu Build(MainViewModel main, RecentRow row, UIElement target)
    {
        var entryId = row.Item.EntryId;
        var exists = row.Entry is not null;
        var menu = new ContextMenu { PlacementTarget = target };
        menu.Items.Add(Item(Loc.T("Session_Reconnect"), "", () => main.ConnectEntryCommand.Execute(row), exists, bold: true));
        menu.Items.Add(Item(Loc.T("Search_ShowInTree"), "", () => main.RevealEntry(entryId), exists));
        menu.Items.Add(main.IsFavorite(entryId)
            ? Item(Loc.T("History_Unfavorite"), "", () => main.ToggleFavorite(entryId), exists)
            : Item(Loc.T("History_Favorite"), "", () => main.ToggleFavorite(entryId), exists));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Loc.T("History_Remove"), "", () => main.RemoveFromHistory(row), true));
        menu.Items.Add(Item(Loc.T("History_Clear"), "", main.ClearHistory, true));
        return menu;
    }

    private static MenuItem Item(string text, string glyph, Action action, bool enabled, bool bold = false)
    {
        var item = new MenuItem
        {
            Header = text,
            Icon = new TextBlock { Text = glyph },
            IsEnabled = enabled,
        };
        if (bold)
        {
            item.FontWeight = FontWeights.SemiBold;
        }

        item.Click += (_, _) => action();
        return item;
    }
}
