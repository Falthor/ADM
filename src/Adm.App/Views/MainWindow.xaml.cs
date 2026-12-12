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
using Adm.Core.Logging;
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
        // Journal: what closed the main window (and so ADM), to understand an unexpected close.
        Closing += (_, args) =>
        {
            // A web page (HTML5 session at logoff) must never close ADM.
            if (GatewayBrowser.IsPageClosing())
            {
                args.Cancel = true;
                AdmLog.Warn(LogCategory.App, "Fermeture de la fenêtre principale demandée par une page web (logoff HTML5) : refusée.");
                return;
            }

            AdmLog.Info(LogCategory.App, "Fenêtre principale en fermeture.");
            AdmLog.Debug(LogCategory.App, "Origine de la fermeture : " + new System.Diagnostics.StackTrace(1, false).ToString().Replace(Environment.NewLine, " | ", StringComparison.Ordinal));
        };
        Closed += (_, _) =>
        {
            viewModel.ForgetPsmPasswords();
            App.PendingLogoff = viewModel.EndPvwa();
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
        if (ScreenshotRunner.IsEnabled)
        {
            // README pictures on demo data (CI only): ADM.exe --screenshots <folder> --demo <file>.
            ContentRendered += (_, _) => ScreenshotRunner.Start(this, viewModel);
        }
    }

    private const string AccentKey = "Accent";
    private const string InputBorderKey = "InputBorder";

    private void ShowPane()
    {
        var pane = ViewModel.Pane;
        EntriesTree.Visibility = pane == MainViewModel.PaneConnections ? Visibility.Visible : Visibility.Collapsed;
        FavoritesPane.Visibility = pane == MainViewModel.PaneFavorites ? Visibility.Visible : Visibility.Collapsed;
        RailConnections.IsChecked = pane == MainViewModel.PaneConnections;
        RailFavorites.IsChecked = pane == MainViewModel.PaneFavorites;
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

        // Focus going into the results (click, right-click) or to their menu: the list stays open.
        if (!QuickBox.IsKeyboardFocused && QuickPopup.IsOpen
            && (QuickPopup.StaysOpen || IsInQuickPopup(e.NewFocus as DependencyObject)))
        {
            return;
        }

        QuickPopup.IsOpen = QuickBox.IsKeyboardFocused && QuickBox.Text.Trim().Length > 0;
    }

    private bool IsInQuickPopup(DependencyObject? element)
    {
        for (var d = element; d is not null; d = (d is Visual ? VisualTreeHelper.GetParent(d) : null) ?? LogicalTreeHelper.GetParent(d))
        {
            if (ReferenceEquals(d, QuickList) || ReferenceEquals(d, QuickPopup))
            {
                return true;
            }

            if (d is ContextMenu { PlacementTarget: { } target } && ReferenceEquals(target, QuickList))
            {
                return true;
            }
        }

        return false;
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

    /// <summary>
    /// Click on a result: the entry is selected and shown in the tree, and the search closes (an
    /// open list kept the main window from scrolling). Double-click still connects: the second click
    /// of a double-click arrives while the list is already closed, so it is caught here first.
    /// </summary>
    private void OnQuickListClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not EntryRow row)
        {
            return;
        }

        ViewModel.QuickSelected = row;
        if (e.ClickCount >= 2)
        {
            return;
        }

        ViewModel.RevealEntry(row.Entry.Id);
        _quickCloseTimer?.Stop();
        _quickCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(NativeMethods.GetDoubleClickTime() + 30) };
        _quickCloseTimer.Tick += (_, _) =>
        {
            _quickCloseTimer?.Stop();
            if (!QuickPopup.IsOpen)
            {
                return;
            }

            QuickPopup.StaysOpen = false;
            QuickPopup.IsOpen = false;
            ViewModel.QuickText = string.Empty;
            EntriesTree.Focus();
        };
        _quickCloseTimer.Start();
    }

    private DispatcherTimer? _quickCloseTimer;

    /// <summary>Double-click on a result: connects (Enter does the same).</summary>
    private void OnQuickListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is EntryRow row)
        {
            _quickCloseTimer?.Stop();
            ViewModel.QuickSelected = row;
            QuickPopup.IsOpen = false;
            if (ViewModel.QuickConnectCommand.CanExecute(null))
            {
                ViewModel.QuickConnectCommand.Execute(null);
            }

            e.Handled = true;
        }
    }

    /// <summary>Right-click on a result: Connecter, Afficher dans l'arborescence, Modifier.</summary>
    private void OnQuickListRightClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not EntryRow row)
        {
            return;
        }

        ViewModel.QuickSelected = row;
        // Set before the menu takes the focus, so the results list does not close.
        QuickPopup.StaysOpen = true;
        var menu = new ContextMenu { PlacementTarget = QuickList, Placement = PlacementMode.MousePoint };
        if (row.Entry is SessionEntry)
        {
            menu.Items.Add(new MenuItem
            {
                Header = Loc.T("Search_Connect"),
                FontWeight = FontWeights.SemiBold,
                Icon = MenuGlyph("\uE768"),
                InputGestureText = "Enter",
                Command = new RelayCommand(_ =>
                {
                    QuickPopup.IsOpen = false;
                    ViewModel.ConnectEntryCommand.Execute(row);
                }),
            });
        }

        menu.Items.Add(new MenuItem
        {
            Header = Loc.T("Search_ShowInTree"),
            Icon = MenuGlyph("\uE8A7"),
            Command = new RelayCommand(_ =>
            {
                QuickPopup.IsOpen = false;
                ViewModel.RevealEntry(row.Entry.Id);
                EntriesTree.Focus();
            }),
        });
        menu.Items.Add(new MenuItem
        {
            Header = Loc.T("Menu_EditEntry"),
            Icon = MenuGlyph("\uE70F"),
            Command = new RelayCommand(_ =>
            {
                QuickPopup.IsOpen = false;
                ViewModel.EditEntryCommand.Execute(row);
            }),
        });

        // The results list is a popup that closes when it loses the mouse: keep it while the menu is open.
        menu.Closed += (_, _) => QuickPopup.StaysOpen = false;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static TextBlock MenuGlyph(string glyph) => new() { Text = glyph };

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
        ShortcutAction.ExpandAll, ShortcutAction.CollapseAll,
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

    /// <summary>Pill "Clé SSH valide jusqu'à…": Renouveler / Oublier.</summary>
    private void OnSshKeyClick(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (UIElement)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = Loc.T("Ssh_KeyRenew"), Command = ViewModel.RenewSshKeyCommand });
        menu.Items.Add(new MenuItem { Header = Loc.T("Ssh_KeyForget"), Command = ViewModel.ForgetSshKeyCommand });
        menu.IsOpen = true;
    }

    private void OnTreeMenuOpened(object sender, RoutedEventArgs e) => ViewModel.OnContextMenuOpening();

    /// <summary>Same menu as in the Connections tree, for a favorite (home card or rail "Favoris").</summary>
    public void OpenEntryMenu(Guid entryId, UIElement target)
    {
        if (EntriesTree.ContextMenu is not { } menu || !ViewModel.SelectForMenu(entryId))
        {
            return;
        }

        menu.DataContext = ViewModel;
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.MousePoint;

        // Back to the tree afterwards, so its own right-click works as before.
        void Restore(object? sender, RoutedEventArgs args)
        {
            menu.Closed -= Restore;
            menu.ClearValue(ContextMenu.PlacementTargetProperty);
            menu.ClearValue(ContextMenu.PlacementProperty);
        }

        menu.Closed += Restore;
        menu.IsOpen = true;
    }

    private void OnFavoritesPaneRightClick(object sender, MouseButtonEventArgs e)
    {
        var d = e.OriginalSource as DependencyObject;
        while (d is not null && d is not ListBoxItem)
        {
            d = VisualTreeHelper.GetParent(d);
        }

        if (d is ListBoxItem { DataContext: EntryRow row } item)
        {
            item.IsSelected = true;
            OpenEntryMenu(row.Entry.Id, item);
            e.Handled = true;
        }
    }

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
    private static TreeViewItem? HitRow(object? source)
    {
        for (var d = source as DependencyObject; d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TreeViewItem row)
            {
                return row;
            }
        }

        return null;
    }

    private void OnTreeClick(object sender, MouseButtonEventArgs e)
    {
        if (_resetOnUp && _pressed is { } pressed)
        {
            // Plain click on a row of a multiple selection, without dragging: this row only.
            ViewModel.SelectOnly(pressed);
        }

        _pressed = null;
        _resetOnUp = false;

        // Plain click on an entry with an open session: shows its tab.
        if (Keyboard.Modifiers == ModifierKeys.None && !ViewModel.IsFiltering
            && HitRow(e.OriginalSource)?.DataContext is TreeItemViewModel { HasSession: true, IsRenaming: false } active)
        {
            ViewModel.ShowSessionOf(active.Entry);
            return;
        }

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
        if (tab is SessionTabViewModel { IsUndocked: true } detached)
        {
            // Tab whose session is in its own window: show it or dock it back.
            menu.Items.Add(Item(Loc.T("Session_ShowWindow"), "\uE8A7", detached.ShowWindowCommand, bold: true));
            menu.Items.Add(Item(Loc.T("Menu_Dock"), "\uE8A0", vm.UndockTabCommand));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Loc.T("Menu_Reconnect"), "\uE72C", vm.ReconnectCommand, gestures["Reconnect"]));
            menu.Items.Add(Item(Loc.T("Menu_Disconnect"), "\uE7E8", vm.DisconnectCommand));
            menu.Items.Add(new Separator());
        }
        else if (tab is GatewayTabViewModel { IsUndocked: true } detachedGateway)
        {
            menu.Items.Add(Item(Loc.T("Session_ShowWindow"), "\uE8A7", detachedGateway.ShowWindowCommand, bold: true));
            menu.Items.Add(Item(Loc.T("Menu_Dock"), "\uE8A0", vm.UndockTabCommand));
            menu.Items.Add(new Separator());
        }
        else if (tab is GatewayTabViewModel gateway)
        {
            menu.Items.Add(Item(Loc.T("Menu_Undock"), "\uE8A7", vm.UndockTabCommand, bold: true));
            if (!gateway.IsEmergency)
            {
                menu.Items.Add(Item(Loc.T("Menu_ShowInTree"), "\uE8B7", vm.ShowInTreeCommand));
            }

            menu.Items.Add(new Separator());
        }
        else if (tab is SessionTabViewModel)
        {
            menu.Items.Add(Item(Loc.T("Menu_Reconnect"), "\uE72C", vm.ReconnectCommand, gestures["Reconnect"], bold: true));
            menu.Items.Add(Item(Loc.T("Menu_Disconnect"), "\uE7E8", vm.DisconnectCommand));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Loc.T("Menu_Undock"), "\uE8A7", vm.UndockTabCommand));
            menu.Items.Add(Item(Loc.T("Session_FullScreen"), "\uE740", vm.FullScreenTabCommand));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(Loc.T("Menu_ShowInTree"), "\uE8B7", vm.ShowInTreeCommand));
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(Item(Loc.T("Menu_CloseTab"), "\uE711", vm.CloseTabCommand, gestures["CloseTab"]));
        menu.Items.Add(Item(Loc.T("Menu_CloseOtherTabs"), "\uE711", vm.CloseOtherTabsCommand));
        // A detached tab is not selected: that would bring its window over this menu.
        if (tab is not SessionTabViewModel { IsUndocked: true } and not GatewayTabViewModel { IsUndocked: true })
        {
            vm.SelectedTab = tab;
        }

        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>
    /// Right-click selects the row first, so the menu acts on it. Ctrl / Shift add rows to the
    /// selection, and a row already in a multiple selection keeps the whole selection.
    /// </summary>
    private void OnItemRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TreeViewItem { DataContext: TreeItemViewModel row } item || !IsDirectHit(item, e))
        {
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            ViewModel.SelectRangeTo(row);
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            if (!ViewModel.IsInSelection(row) || !ViewModel.IsMultiSelection)
            {
                ViewModel.ToggleInSelection(row);
            }
        }
        else if (!(ViewModel.IsMultiSelection && ViewModel.IsInSelection(row)))
        {
            item.IsSelected = true;
            item.Focus();
        }
    }

    // ---- Multiple selection and drag and drop ----

    private const string DragFormat = "ADM.Entries";
    private Point _dragStart;
    private TreeItemViewModel? _pressed;
    private bool _resetOnUp;
    private TreeItemViewModel? _dropTarget;
    private DispatcherTimer? _expandTimer;

    /// <summary>
    /// Ctrl + click adds or removes a row, Shift + click selects a range. A plain click on a row
    /// of a multiple selection keeps it until the button is released, so the group can be dragged.
    /// </summary>
    private void OnItemMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TreeViewItem { DataContext: TreeItemViewModel row } item || !IsDirectHit(item, e) || row.IsRenaming || IsInToggle(e))
        {
            return;
        }

        _pressed = row;
        _resetOnUp = false;
        _dragStart = e.GetPosition(EntriesTree);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ViewModel.ToggleInSelection(row);
            _pressed = null;
            e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            ViewModel.SelectRangeTo(row);
            _pressed = null;
            e.Handled = true;
        }
        else if (ViewModel.IsMultiSelection && ViewModel.IsInSelection(row) && e.ClickCount == 1)
        {
            _resetOnUp = true;
            e.Handled = true;
        }
    }

    private static bool IsInToggle(MouseButtonEventArgs e)
    {
        for (var d = e.OriginalSource as DependencyObject; d is not null and not TreeViewItem; d = VisualTreeHelper.GetParent(d))
        {
            if (d is ToggleButton)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The button moved far enough on a row: drag that row, or the whole selection when the row is in it.</summary>
    private void OnTreeMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressed is not { } pressed || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var position = e.GetPosition(EntriesTree);
        if (Math.Abs(position.X - _dragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(position.Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var entries = ViewModel.IsInSelection(pressed) ? ViewModel.SelectedEntries : new[] { pressed.Entry };
        _pressed = null;
        _resetOnUp = false;
        if (entries.Count == 0)
        {
            return;
        }

        var ids = entries.Select(x => x.Id).ToArray();
        try
        {
            DragDrop.DoDragDrop(EntriesTree, new DataObject(DragFormat, ids), DragDropEffects.Move);
        }
        finally
        {
            SetDropTarget(null);
        }
    }

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragDropEffects.None;
        e.Handled = true;
        if (e.Data.GetData(DragFormat) is not Guid[] ids)
        {
            SetDropTarget(null);
            return;
        }

        var (folderId, highlight) = DropFolder(e.OriginalSource);
        if (ViewModel.CanDrop(ViewModel.EntriesByIds(ids), folderId))
        {
            e.Effects = DragDropEffects.Move;
            SetDropTarget(highlight);
        }
        else
        {
            SetDropTarget(null);
        }

        AutoScroll(e.GetPosition(EntriesTree));
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e) => SetDropTarget(null);

    private void OnTreeDrop(object sender, DragEventArgs e)
    {
        SetDropTarget(null);
        e.Handled = true;
        if (e.Data.GetData(DragFormat) is not Guid[] ids)
        {
            return;
        }

        var (folderId, _) = DropFolder(e.OriginalSource);
        var entries = ViewModel.EntriesByIds(ids);
        if (ViewModel.CanDrop(entries, folderId))
        {
            ViewModel.MoveEntries(entries, folderId, confirmContents: true);
        }
    }

    /// <summary>Folder that receives a drop: the folder under the mouse, the folder of the entry under it, or the root.</summary>
    private static (Guid? FolderId, TreeItemViewModel? Highlight) DropFolder(object source)
    {
        TreeViewItem? hit = null;
        for (var d = source as DependencyObject; d is not null && hit is null; d = VisualTreeHelper.GetParent(d))
        {
            hit = d as TreeViewItem;
        }

        if (hit?.DataContext is not TreeItemViewModel row)
        {
            return (null, null);
        }

        if (row.IsFolder)
        {
            return (row.Entry.Id, row);
        }

        // An entry: its own folder receives the drop.
        for (var d = VisualTreeHelper.GetParent(hit); d is not null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is TreeViewItem { DataContext: TreeItemViewModel parent })
            {
                return (row.Entry.ParentId, parent);
            }
        }

        return (row.Entry.ParentId, null);
    }

    /// <summary>Outlines the receiving folder; a closed folder opens after a short hover.</summary>
    private void SetDropTarget(TreeItemViewModel? target)
    {
        if (ReferenceEquals(target, _dropTarget))
        {
            return;
        }

        if (_dropTarget is not null)
        {
            _dropTarget.IsDropTarget = false;
        }

        _dropTarget = target;
        _expandTimer?.Stop();
        if (target is null)
        {
            return;
        }

        target.IsDropTarget = true;
        if (!target.IsExpanded && target.Children.Count > 0)
        {
            _expandTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            _expandTimer.Tick += (_, _) =>
            {
                _expandTimer?.Stop();
                if (ReferenceEquals(_dropTarget, target))
                {
                    target.IsExpanded = true;
                    ViewModel.OnFolderExpanded(target, true);
                }
            };
            _expandTimer.Start();
        }
    }

    /// <summary>Near the top or bottom edge, the tree scrolls while dragging.</summary>
    private void AutoScroll(Point position)
    {
        if (FindChild<ScrollViewer>(EntriesTree) is not { } scroll)
        {
            return;
        }

        const double edge = 24;
        if (position.Y < edge)
        {
            scroll.LineUp();
        }
        else if (position.Y > EntriesTree.ActualHeight - edge)
        {
            scroll.LineDown();
        }
    }

    private static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                return found;
            }

            if (FindChild<T>(child) is { } deeper)
            {
                return deeper;
            }
        }

        return null;
    }

    // ---- Rename in place ----

    private void OnRenameBoxVisible(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is TextBox box && box.IsVisible)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                box.Focus();
                box.SelectAll();
            }));
        }
    }

    private void OnRenameKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: TreeItemViewModel row })
        {
            return;
        }

        if (e.Key is Key.Enter or Key.Escape)
        {
            e.Handled = true;
            ViewModel.EndRename(row, save: e.Key == Key.Enter);
            EntriesTree.Focus();
        }
    }

    private void OnRenameLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: TreeItemViewModel row })
        {
            ViewModel.EndRename(row, save: true);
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
