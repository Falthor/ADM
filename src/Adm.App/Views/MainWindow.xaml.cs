using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core.Localization;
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
        Closed += (_, _) =>
        {
            viewModel.ForgetPsmPasswords();
            viewModel.EndPvwa();
        };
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
            if (command is not null && TextLikeActions.Contains(action))
            {
                command = Guarded(command);
            }
            if (command is null || !KeyGestures.TryParse(Shortcuts.Effective(ViewModel.Settings, action), out var key, out var modifiers))
            {
                continue;
            }

            // Properties rather than a KeyGesture: KeyGesture refuses keys without modifier such as Enter.
            InputBindings.Add(new KeyBinding { Command = command, Key = key, Modifiers = modifiers });
        }
    }

    /// <summary>Actions whose keys (Ctrl+C, Ctrl+V, Insert, Ctrl+Suppr…) also mean something in a text box or a remote session.</summary>
    private static readonly HashSet<ShortcutAction> TextLikeActions = new()
    {
        ShortcutAction.AddEntry, ShortcutAction.Rename, ShortcutAction.Delete, ShortcutAction.CopyEntry,
        ShortcutAction.PasteEntry, ShortcutAction.CopyHost, ShortcutAction.CopyUserName, ShortcutAction.CopyPassword,
    };

    /// <summary>Runs only when the focus is not in a text field or in the RDP session.</summary>
    private static ICommand Guarded(ICommand command) => new RelayCommand(
        p => command.Execute(p),
        p => Keyboard.FocusedElement is not (TextBoxBase or PasswordBox or System.Windows.Interop.HwndHost) && command.CanExecute(p));

    private MainViewModel ViewModel => (MainViewModel)DataContext;

    /// <summary>Lists the PSM passwords kept in memory (never the passwords) and offers to forget them.</summary>
    private void OnPsmPasswordsClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var label in ViewModel.PsmPasswordLabels)
        {
            menu.Items.Add(new MenuItem { Header = label, Style = (Style)FindResource("MenuSection") });
        }

        menu.Items.Add(new MenuItem { Header = Loc.T("PsmPwd_Forget"), Command = ViewModel.ForgetPsmPasswordsCommand });
        menu.IsOpen = true;
    }

    private void OnTreeMenuOpened(object sender, RoutedEventArgs e) => ViewModel.OnContextMenuOpening();

    private void OnTreeSelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e) =>
        ViewModel.SelectedItem = e.NewValue as TreeItemViewModel;

    private void OnTreeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        _revealTimer?.Stop();
        if (ViewModel.SelectedItem?.IsFolder == false && ViewModel.ConnectCommand.CanExecute(null))
        {
            var id = ViewModel.SelectedItem.Entry.Id;
            ViewModel.ConnectCommand.Execute(null);
            if (ViewModel.IsFiltering)
            {
                ViewModel.RevealEntry(id);
            }

            e.Handled = true;
        }
    }

    private DispatcherTimer? _revealTimer;

    /// <summary>
    /// Click on a search result: once it is clear the click is not a double-click,
    /// the search is cleared and the entry is shown in place in the full tree.
    /// </summary>
    private void OnTreeClick(object sender, MouseButtonEventArgs e)
    {
        if (!ViewModel.IsFiltering)
        {
            return;
        }

        TreeViewItem? hit = null;
        for (var d = e.OriginalSource as DependencyObject; d is not null && hit is null; d = VisualTreeHelper.GetParent(d))
        {
            hit = d as TreeViewItem;
        }

        if (hit?.DataContext is not TreeItemViewModel { IsFolder: false } item)
        {
            return;
        }

        var id = item.Entry.Id;
        _revealTimer?.Stop();
        _revealTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(NativeMethods.GetDoubleClickTime() + 50) };
        _revealTimer.Tick += (_, _) =>
        {
            _revealTimer?.Stop();
            if (ViewModel.IsFiltering)
            {
                ViewModel.RevealEntry(id);
                EntriesTree.Focus();
            }
        };
        _revealTimer.Start();
    }

    /// <summary>The selected row is scrolled into view (search result revealed, entry added, etc.).</summary>
    private void OnItemSelected(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, e.OriginalSource) && sender is TreeViewItem item)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(item.BringIntoView));
        }
    }

    private static class NativeMethods
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern uint GetDoubleClickTime();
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

    /// <summary>Right-click on a tab: Reconnect, Disconnect, Full screen, Show in tree, Close (like RDM).</summary>
    private void OnTabRightClick(object sender, MouseButtonEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null && d is not ListBoxItem)
        {
            d = VisualTreeHelper.GetParent(d);
        }

        if (d is not ListBoxItem { DataContext: TabViewModel tab } item)
        {
            return;
        }

        var vm = ViewModel;
        var gestures = vm.Gestures;
        MenuItem Item(string text, string glyph, ICommand command, string gesture = "", bool bold = false)
        {
            var menuItem = new MenuItem
            {
                Header = text,
                Icon = new TextBlock { Text = glyph },
                Command = command,
                CommandParameter = tab,
                InputGestureText = gesture,
            };
            if (bold)
            {
                menuItem.FontWeight = FontWeights.SemiBold;
            }

            return menuItem;
        }

        var menu = new ContextMenu { PlacementTarget = item };
        if (tab is SessionTabViewModel session)
        {
            menu.Items.Add(Item(Loc.T("Menu_Reconnect"), "\uE72C", vm.ReconnectCommand, gestures["Reconnect"], bold: true));
            menu.Items.Add(Item(Loc.T("Menu_Disconnect"), "\uE7E8", vm.DisconnectCommand));
            menu.Items.Add(new Separator());
            menu.Items.Add(session.IsUndocked
                ? Item(Loc.T("Menu_Dock"), "\uE8A0", vm.UndockTabCommand)
                : Item(Loc.T("Menu_Undock"), "\uE8A7", vm.UndockTabCommand));
            menu.Items.Add(Item(Loc.T("Session_FullScreen"), "\uE740", vm.FullScreenTabCommand));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Loc.T("Menu_ShowInTree"), "\uE8B7", vm.ShowInTreeCommand));
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(Item(Loc.T("Menu_CloseTab"), "\uE711", vm.CloseTabCommand, gestures["CloseTab"]));
        menu.Items.Add(Item(Loc.T("Menu_CloseOtherTabs"), "\uE711", vm.CloseOtherTabsCommand));
        vm.SelectedTab = tab;
        menu.IsOpen = true;
        e.Handled = true;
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
