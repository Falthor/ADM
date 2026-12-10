using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Adm.App.ViewModels;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>Home tab (see <see cref="ViewModels.HomeTabViewModel"/>).</summary>
public partial class HomeView : UserControl
{
    private const string FavoriteFormat = "Adm.Favorite";
    private Point? _dragStart;

    public HomeView()
    {
        InitializeComponent();
    }

    private HomeTabViewModel? ViewModel => DataContext as HomeTabViewModel;

    // Favorites: drag a card onto another one to take its place.
    private void OnFavoriteDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(this);

    private void OnFavoriteMove(object sender, MouseEventArgs e)
    {
        if (_dragStart is not { } start || e.LeftButton != MouseButtonState.Pressed
            || sender is not FrameworkElement { DataContext: EntryRow row } card)
        {
            return;
        }

        var delta = e.GetPosition(this) - start;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragStart = null;
        DragDrop.DoDragDrop(card, new DataObject(FavoriteFormat, row.Entry.Id), DragDropEffects.Move);
    }

    private void OnFavoriteDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(FavoriteFormat) ? DragDropEffects.Move : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFavoriteDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(FavoriteFormat) is Guid moved && sender is FrameworkElement { DataContext: EntryRow target } && ViewModel is { } vm)
        {
            vm.Main.MoveFavorite(moved, target.Entry.Id);
        }

        e.Handled = true;
    }

    /// <summary>Right-click on a favorite card: the same menu as in the Connections tree.</summary>
    private void OnFavoriteRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: EntryRow row } card && Window.GetWindow(this) is MainWindow main)
        {
            main.OpenEntryMenu(row.Entry.Id, card);
            e.Handled = true;
        }
    }

        // Last connections: right-click menu.
    private void OnRecentRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RecentRow row } line || ViewModel is not { } home)
        {
            return;
        }

        var menu = HistoryMenu.Build(home.Main, row, line);
        menu.IsOpen = true;
        e.Handled = true;
    }
}
