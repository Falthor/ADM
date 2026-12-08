using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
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
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.Pane))
            {
                ShowPane();
            }
            else if (e.PropertyName == nameof(MainViewModel.KeePassState))
            {
                ShowKeePassState();
            }
        };
        ThemeManager.Changed += (_, _) => ShowKeePassState();
        ApplyShortcuts();
        ShowKeePassState();
    }

    private const string AccentKey = "Accent";
    private const string InputBorderKey = "InputBorder";

    private void ShowPane()
    {
        var pane = ViewModel.Pane;
        EntriesTree.Visibility = pane == MainViewModel.PaneConnections ? Visibility.Visible : Visibility.Collapsed;
        FavoritesPane.Visibility = pane == MainViewModel.PaneFavorites ? Visibility.Visible : Visibility.Collapsed;
        RecentPane.Visibility = pane == MainViewModel.PaneRecent ? Visibility.Visible : Visibility.Collapsed;
        RailConnections.IsChecked = pane == MainViewModel.PaneConnections;
        RailFavorites.IsChecked = pane == MainViewModel.PaneFavorites;
        RailRecent.IsChecked = pane == MainViewModel.PaneRecent;
    }

    private void ShowKeePassState() =>
        KeePassDot.SetResourceReference(Shape.FillProperty, ViewModel.KeePassState switch
        {
            KeePassState.Unlocked => "Success",
            KeePassState.Unavailable => "Warning",
            _ => "TextFaint",
        });

    /// <summary>"+ Nouvelle": its menu opens below the button.</summary>
    private void OnNewClick(object sender, RoutedEventArgs e)
    {
        if (NewButton.ContextMenu is { } menu)
        {
            menu.DataContext = DataContext;
            menu.PlacementTarget = NewButton;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    private void OnFilterTextChanged(object sender, TextChangedEventArgs e) =>
        FilterPlaceholder.Visibility = FilterBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnQuickTextChanged(object sender, TextChangedEventArgs e)
    {
        QuickPlaceholder.Visibility = QuickBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        QuickPopup.IsOpen = QuickBox.IsKeyboardFocused && QuickBox.Text.Trim().Length > 0;
    }

    private void OnQuickFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        var brushKey = QuickBox.IsKeyboardFocused ? AccentKey : InputBorderKey;
        QuickBorder.SetResourceReference(Border.BorderBrushProperty, brushKey);
        QuickPopup.IsOpen = QuickBox.IsKeyboardFocused && QuickBox.Text.Trim().Length > 0;
    }

    /// <summary>Up/Down move in the results, Enter connects, Escape clears.</summary>
    private void OnQuickKeyDown(object sender, KeyEventArgs e)
    {
        var matches = ViewModel.QuickMatches;
        switch (e.Key)
        {
            case Key.Down or Key.Up when matches.Count > 0:
                var index = ViewModel.QuickSelected is { } current ? matches.ToList().IndexOf(current) : -1;
                index = Math.Clamp(index + (e.Key == Key.Down ? 1 : -1), 0, matches.Count - 1);
                ViewModel.QuickSelected = matches[index];
                QuickList.ScrollIntoView(matches[index]);
                e.Handled = true;
                break;
            case Key.Enter:
                QuickPopup.IsOpen = false;
                if (ViewModel.QuickConnectCommand.CanExecute(null))
                {
                    ViewModel.QuickConnectCommand.Execute(null);
                }

                e.Handled = true;
                break;
            case Key.Escape:
                ViewModel.QuickText = string.Empty;
                QuickPopup.IsOpen = false;
                EntriesTree.Focus();
                e.Handled = true;
                break;
        }
    }

    private void OnQuickListClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is EntryRow row)
        {
            ViewModel.QuickSelected = row;
            QuickPopup.IsOpen = false;
            if (ViewModel.QuickConnectCommand.CanExecute(null))
            {
                ViewModel.QuickConnectCommand.Execute(null);
            }
        }
    }

    /// <summary>Favorites and Recent lists: double-click or Enter connects.</summary>
    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBox { SelectedItem: { } item } && (e.OriginalSource as FrameworkElement)?.DataContext == item)
        {
            ViewModel.ConnectEntryCommand.Execute(item);
            e.Handled = true;
        }
    }

    private void OnRowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is ListBox { SelectedItem: { } item })
        {
            ViewModel.ConnectEntryCommand.Execute(item);
            e.Handled = true;
        }
    }

    /// <summary>Rebuilds the window's key bindings from the user's shortcuts.</summary>
    private void ApplyShortcuts()
    {
        InputBindings.Clear();
        var focusSearch = new RelayCommand(_ =>
        {
            ViewModel.Pane = MainViewModel.PaneConnections;
            FilterBox.Focus();
            FilterBox.SelectAll();
        });
        var focusQuickConnect = new RelayCommand(_ =>
        {
            QuickBox.Focus();
            QuickBox.SelectAll();
        });
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            ICommand? command = action switch
            {
                ShortcutAction.QuickSearch => focusSearch,
                ShortcutAction.QuickConnect => focusQuickConnect,
                _ => ViewModel.CommandFor(action),
            };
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
