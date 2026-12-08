using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var viewModel = new MainViewModel(new DialogService(this));
        DataContext = viewModel;
        viewModel.ShortcutsChanged += (_, _) => ApplyShortcuts();
        ApplyShortcuts();
    }

    /// <summary>Rebuilds the window's key bindings from the user's shortcuts.</summary>
    private void ApplyShortcuts()
    {
        InputBindings.Clear();
        var focusSearch = new RelayCommand(_ =>
        {
            FilterBox.Focus();
            FilterBox.SelectAll();
        });
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            ICommand? command = action == ShortcutAction.QuickSearch ? focusSearch : ViewModel.CommandFor(action);
            if (command is null || !KeyGestures.TryParse(Shortcuts.Effective(ViewModel.Settings, action), out var key, out var modifiers))
            {
                continue;
            }

            // Properties rather than a KeyGesture: KeyGesture refuses keys without modifier such as Enter.
            InputBindings.Add(new KeyBinding { Command = command, Key = key, Modifiers = modifiers });
        }
    }

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e) =>
        ViewModel.SelectedItem = e.NewValue as TreeItemViewModel;

    private void OnTreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel.SelectedItem?.IsFolder == false && ViewModel.ConnectCommand.CanExecute(null))
        {
            ViewModel.ConnectCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnItemExpanded(object sender, RoutedEventArgs e) => Track(e, expanded: true);

    private void OnItemCollapsed(object sender, RoutedEventArgs e) => Track(e, expanded: false);

    private void Track(RoutedEventArgs e, bool expanded)
    {
        if (e.OriginalSource is TreeViewItem { DataContext: TreeItemViewModel item })
        {
            ViewModel.OnFolderExpanded(item, expanded);
        }
    }

    /// <summary>Right-click selects the item first, so the context menu acts on it.</summary>
    private void OnItemRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is TreeViewItem item && IsDirectHit(item, e))
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    private static bool IsDirectHit(TreeViewItem item, MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TreeViewItem hit)
            {
                return ReferenceEquals(hit, item);
            }
        }

        return false;
    }
}
