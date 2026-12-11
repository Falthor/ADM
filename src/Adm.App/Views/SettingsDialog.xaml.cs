using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Adm.App.Controls;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Storage;
using Microsoft.Win32;
using Adm.Core.Localization;
using Adm.Core.Logging;

namespace Adm.App.Views;

public partial class SettingsDialog : Window
{
    private readonly UserSettings _settings;
    private readonly List<UserVariable> _variablesResult;
    private readonly ObservableCollection<UserVariable> _variables;
    private readonly Func<KeePassDatabase, Task<KeePassTree?>> _listKeePass;
    private readonly Workspace _workspace;
    private readonly List<PlatformRow> _platformRows;
    private readonly KeePassSettingsViewModel _keePass;
    private readonly KeePassSettingsViewModel _keeperCredentials;
    private readonly IKeeperSession _keeper;

    /// <param name="variables">Copy of the user's variables, replaced in place on OK.</param>
    /// <param name="listKeePass">Reads the tree of a base through the plugin (never a password).</param>
    /// <param name="keeper">The Keeper vault of this ADM (sign in, list the records).</param>
    public SettingsDialog(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<KeePassDatabase, Task<KeePassTree?>> listKeePass, IKeeperSession keeper)
    {
        InitializeComponent();
        _settings = settings;
        _variablesResult = variables;
        _variables = new ObservableCollection<UserVariable>(variables.Select(v => v.Clone()).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase));
        VariablesGrid.ItemsSource = _variables;
        _listKeePass = listKeePass;
        _workspace = workspace;

        _keePass = new KeePassSettingsViewModel(settings, workspace.Data, PickEntryAsync, listKeePass, BrowseKdbx,
            message => TopWindow.Show(message, "ADM", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK,
            PlatformsUsing) { ChooseMode = () => CredentialModeDialog.Ask(this, keeper: false) };
        KeePassPage.DataContext = _keePass;
        UpdateKeePassStatus();

        _keeper = keeper;
        _keeperCredentials = new KeePassSettingsViewModel(settings, workspace.Data, PickKeeperRecordAsync, _ => ListKeeperAsync(), BrowseKdbx,
            message => TopWindow.Show(message, "ADM", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK,
            PlatformsUsing, keeper: true) { ChooseMode = () => CredentialModeDialog.Ask(this, keeper: true) };
        KeeperPage.DataContext = _keeperCredentials;
        KeeperEmailBox.Text = settings.KeeperEmail;

        UpdateKeeperStatus();
        EntriesPathBox.Text = string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath;
        LogFolderBox.Text = AdmLog.Folder;
        LogFolderHint.Text = Loc.F("Storage_LogHint", AdmLog.RetentionDays);
        LoadJournalPage();
        LoadAboutPage();

        PersonalUserBox.Text = settings.PersonalCredentials.UserName;
        var personalPassword = Secrets.Unprotect(settings.PersonalCredentials.ProtectedPassword);
        _personalPasswordUnreadable = personalPassword is null;
        PersonalPasswordBox.Password = personalPassword ?? string.Empty;
        PersonalUnreadableText.Visibility = _personalPasswordUnreadable ? Visibility.Visible : Visibility.Collapsed;

        _platformRows = workspace.Platforms
            .Select(p => new PlatformRow(p, settings.LoginModeOf(p.Id), settings.PlatformKeePassCredentials.GetValueOrDefault(p.Id), settings.PlatformManualLogins.GetValueOrDefault(p.Id), id => _keePass.NameOf(id) ?? _keeperCredentials.NameOf(id)))
            .ToList();
        foreach (var row in _platformRows)
        {
            row.StateChanged += (_, _) => UpdateLinkedCount();
        }

        PlatformList.ItemsSource = _platformRows;
        UpdateLinkedCount();
        if (workspace.Platforms.Count == 0)
        {
            NoPlatformText.Text = Loc.F("Settings_NoPlatform", AppPaths.ItConfigFile);
            NoPlatformText.Visibility = Visibility.Visible;
        }

        // Accessibilité: previewed live on the copy being edited; Cancel puts the saved sizes back.
        settings.Accessibility ??= new AccessibilitySettings();
        AccessibilityPage.DataContext = new AccessibilityViewModel(settings.Accessibility);

        _originalTheme = settings.Theme;
        _originalAccent = settings.AccentColor;
        BuildAppearance();
        Closed += (_, _) =>
        {
            if (DialogResult != true)
            {
                // Cancel: the live preview goes back to the saved theme.
                ThemeManager.Apply(_originalTheme, _originalAccent);
            }
        };

        LanguageBox.ItemsSource = LanguageChoices;
        LanguageBox.SelectedItem = LanguageChoices.FirstOrDefault(c => c.Code == settings.Language) ?? LanguageChoices[0];
        _shortcuts = Enum.GetValues<ShortcutAction>().Select(a => new ShortcutRow(a, Shortcuts.Effective(settings, a))).ToList();
        ShortcutsGrid.ItemsSource = _shortcuts;
        MenuList.SelectedIndex = 0;
        Loaded += (_, _) => FitCurrentList();
    }

    private readonly List<ShortcutRow> _shortcuts;
    private readonly bool _personalPasswordUnreadable;

    private void OnEditShortcut(object sender, RoutedEventArgs e)
    {
        if (ShortcutsGrid.SelectedItem is ShortcutRow row)
        {
            var dialog = new ShortcutDialog(row.Label, row.Gesture) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                row.Gesture = Shortcuts.Normalize(dialog.Gesture);
            }
        }
    }

    private void OnDisableShortcut(object sender, RoutedEventArgs e)
    {
        if (ShortcutsGrid.SelectedItem is ShortcutRow row)
        {
            row.Gesture = string.Empty;
        }
    }

    private void OnDefaultShortcut(object sender, RoutedEventArgs e)
    {
        if (ShortcutsGrid.SelectedItem is ShortcutRow row)
        {
            row.Gesture = Shortcuts.Defaults[row.Action];
        }
    }

    private void OnResetAllShortcuts(object sender, RoutedEventArgs e)
    {
        foreach (var row in _shortcuts)
        {
            row.Gesture = Shortcuts.Defaults[row.Action];
        }
    }

    private readonly string _originalTheme;
    private readonly string _originalAccent;

    /// <summary>Theme and accent pastilles, applied at once (live preview).</summary>
    private void BuildAppearance()
    {
        var themes = new (string Value, string LabelKey, Brush Fill)[]
        {
            (Themes.Light, "Theme_Light", ThemeManager.Brush("#F3F3F3")),
            (Themes.Dark, "Theme_Dark", ThemeManager.Brush("#202020")),
            (Themes.Blue, "Theme_Blue", ThemeManager.Brush("#16233A")),
        };
        foreach (var (value, labelKey, fill) in themes)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("ThemeSwatch"),
                Content = Loc.T(labelKey),
                Background = fill,
                GroupName = "Theme",
                IsChecked = string.Equals(_settings.Theme, value, StringComparison.OrdinalIgnoreCase),
            };
            swatch.Checked += (_, _) =>
            {
                _settings.Theme = value;
                ThemeManager.Apply(_settings);
            };
            ThemePanel.Children.Add(swatch);
        }

        var current = string.IsNullOrEmpty(_settings.AccentColor) ? ThemeManager.DefaultAccent : _settings.AccentColor;
        foreach (var accent in ThemeManager.Accents)
        {
            var swatch = new RadioButton
            {
                Style = (Style)FindResource("AccentSwatch"),
                Background = ThemeManager.Brush(accent.Light),
                ToolTip = Loc.T(accent.LabelKey),
                GroupName = "Accent",
                IsChecked = string.Equals(current, accent.Light, StringComparison.OrdinalIgnoreCase),
            };
            swatch.Checked += (_, _) =>
            {
                _settings.AccentColor = accent.Light == ThemeManager.DefaultAccent ? string.Empty : accent.Light;
                ThemeManager.Apply(_settings);
            };
            AccentPanel.Children.Add(swatch);
        }
    }

    /// <summary>Opens a page: "Appearance", "General", "KeePass", "Psm", "Variables", "Shortcuts" or "Storage".</summary>
    /// <summary>Paramètres &gt; KeePass on these Identifiants (or base).</summary>
    public void SelectKeePassItem(string id) => _keePass.Select(id);

    /// <summary>Paramètres &gt; Keeper on these Identifiants.</summary>
    public void SelectKeeperItem(string id) => _keeperCredentials.Select(id);

    public void ShowPage(string name)
    {
        foreach (var item in MenuList.Items.OfType<ListBoxItem>())
        {
            if (string.Equals(item.Tag as string, name + "Page", StringComparison.Ordinal))
            {
                MenuList.SelectedItem = item;
            }
        }
    }

    private void OnMenuChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = (MenuList.SelectedItem as ListBoxItem)?.Tag as string;
        if (selected == "PsmPage")
        {
            // Identifiants may have been renamed or deleted on the KeePass page.
            foreach (var row in _platformRows)
            {
                row.RefreshCredential();
            }
        }

        foreach (var item in MenuList.Items.OfType<ListBoxItem>())
        {
            if (item.Tag is string pageName && FindName(pageName) is FrameworkElement page)
            {
                page.Visibility = pageName == selected ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        FitCurrentList();
    }

    /// <summary>KeePass / Keeper: the window grows so that up to 15 lines show, then the list scrolls.</summary>
    private void FitCurrentList()
    {
        var selected = (MenuList.SelectedItem as ListBoxItem)?.Tag as string;
        if (selected is "KeePassPage" or "KeeperPage")
        {
            var keeper = selected == "KeeperPage";
            Dispatcher.BeginInvoke(() => FitToList(keeper ? KeeperList : KeePassList, keeper ? _keeperCredentials : _keePass),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>Lines shown at most before the list scrolls (Paramètres &gt; KeePass / Keeper).</summary>
    private const int ListLines = 15;

    /// <summary>
    /// Makes the window tall enough for up to <see cref="ListLines"/> lines of the list, never
    /// taller than 90 % of the screen (the list then scrolls). The window never shrinks here.
    /// </summary>
    private void FitToList(ListBox list, KeePassSettingsViewModel model)
    {
        if (!IsLoaded || WindowState != WindowState.Normal || list.ActualHeight <= 0)
        {
            return;
        }

        var row = list.ItemContainerGenerator.ContainerFromIndex(0) is FrameworkElement first && first.ActualHeight > 0
            ? first.ActualHeight
            : (double)FindResource("Density.ListRow") + 1;
        var lines = Math.Min(ListLines, Math.Max(model.LineCount, 1));
        var missing = lines * row + 6 - list.ActualHeight;
        if (missing <= 1)
        {
            return;
        }

        // List units → window units (forms and lists sizes).
        var toWindow = list.TransformToAncestor(this).TransformBounds(new Rect(0, 0, 1, 1)).Height;
        Zoom.GrowHeight(this, missing * toWindow);
    }

    /// <summary>Ctrl+F: search box of the KeePass or Keeper page.</summary>
    private void OnPreviewKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.F || System.Windows.Input.Keyboard.Modifiers != System.Windows.Input.ModifierKeys.Control)
        {
            return;
        }

        var box = KeePassPage.Visibility == Visibility.Visible ? KeePassSearch
            : KeeperPage.Visibility == Visibility.Visible ? KeeperSearch : null;
        if (box is not null)
        {
            box.Focus();
            box.SelectAll();
            e.Handled = true;
        }
    }

    private void OnAddVariable(object sender, RoutedEventArgs e)
    {
        var dialog = new VariableDialog(new UserVariable(), _variables.Select(v => v.Name)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            InsertSorted(dialog.Variable);
        }
    }

    private void OnEditVariable(object sender, RoutedEventArgs e)
    {
        if (VariablesGrid.SelectedItem is not UserVariable selected)
        {
            return;
        }

        var dialog = new VariableDialog(selected.Clone(), _variables.Where(v => !ReferenceEquals(v, selected)).Select(v => v.Name)) { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            _variables.Remove(selected);
            InsertSorted(dialog.Variable);
        }
    }

    private void InsertSorted(UserVariable variable)
    {
        var index = 0;
        while (index < _variables.Count && string.Compare(_variables[index].Name, variable.Name, StringComparison.OrdinalIgnoreCase) < 0)
        {
            index++;
        }

        _variables.Insert(index, variable);
        VariablesGrid.SelectedItem = variable;
        VariablesGrid.ScrollIntoView(variable);
    }

    private void OnShowAllVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_workspace, null, withFolderContext: false) { Owner = this }.ShowDialog();

    private void OnRemoveVariable(object sender, RoutedEventArgs e)
    {
        if (VariablesGrid.SelectedItem is UserVariable variable
            && TopWindow.Show(Loc.F("Settings_DeleteVariable", variable.Token),
                "ADM", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _variables.Remove(variable);
        }
    }

    private static readonly LanguageChoice[] LanguageChoices =
    {
        new(Loc.Automatic, Loc.T("Langue_Automatique")),
        new(Loc.French, "Français"),
        new(Loc.English, "English"),
    };

    private sealed record LanguageChoice(string Code, string Label);

    private void ApplyFields()
    {
        // Paramètres › Journal: "info" is the default, stored as empty so that IT's logLevel applies.
        var itDefault = AdmLog.ParseLevel(_workspace.ItConfig.LogLevel) == AdmLogLevel.Debug ? AdmLogLevel.Debug : AdmLogLevel.Info;
        var chosen = LevelDebug.IsChecked == true ? AdmLogLevel.Debug : AdmLogLevel.Info;
        _settings.LogLevel = chosen == itDefault ? string.Empty : chosen == AdmLogLevel.Debug ? "debug" : "info";
        _settings.KeeperEmail = KeeperEmailBox.Text.Trim();
        _settings.KeeperServer = UserSettings.DefaultKeeperServer;
        _settings.Language = (LanguageBox.SelectedItem as LanguageChoice)?.Code ?? Loc.Automatic;
        var personalPassword = PersonalPasswordBox.Password;
        _settings.PersonalCredentials = new PersonalCredentials
        {
            UserName = PersonalUserBox.Text.Trim(),
            // An unreadable password left empty is kept as is (it may be readable from the user's usual profile).
            ProtectedPassword = _personalPasswordUnreadable && personalPassword.Length == 0
                ? _settings.PersonalCredentials.ProtectedPassword
                : Secrets.Protect(personalPassword),
        };
        // The default location is stored as empty, so it follows the user's AppData.
        var entriesPath = EntriesPathBox.Text.Trim();
        _settings.EntriesPath = string.Equals(entriesPath, AppPaths.DefaultEntriesFile, StringComparison.OrdinalIgnoreCase) ? string.Empty : entriesPath;
    }

    /// <summary>"Configurer…": method tiles (step 1), then the settings of the chosen method (step 2).</summary>
    private void OnConfigureMethod(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlatformRow row } || !row.CanConfigure)
        {
            return;
        }

        ApplyFields();
        var dialog = new PsmMethodDialog(row.Platform, row.Mode, row.CredentialId, row.ManualLogin, row.HasConfiguration, _settings.KeePassExePath,
            _keePass.Choices().Concat(_keeperCredentials.Choices()).ToList(), KeeperEmailBox.Text, _keeper.IsOpen ? _keeper.UserName : null)
        { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            row.Configure(dialog.Mode, dialog.CredentialId, dialog.ManualLogin);
        }
        else if (dialog.ManageRequested)
        {
            // "Gérer…": the KeePass or Keeper page, on the Identifiants chosen (else new ones for this
            // platform), with a band to use them for this platform and come back.
            var keeper = dialog.ManageKeeper;
            var page = keeper ? _keeperCredentials : _keePass;
            var pageName = keeper ? "Keeper" : "KeePass";
            ShowPage(pageName);
            if (dialog.CredentialId is { } id && page.Choices().Any(c => c.Id == id))
            {
                page.Select(id);
            }
            else if (keeper && page.IsEmpty && page.AddCredentialCommand.CanExecute(null))
            {
                var before = page.SelectedCredential;
                page.AddCredentialCommand.Execute(null);
                if (page.SelectedCredential is { } created && !ReferenceEquals(created, before))
                {
                    created.Name = Loc.F("KpCred_PsmName", row.Platform.Name);
                }
            }
            else if (page.SelectedCredential is null && page.Items.FirstOrDefault(i => !i.IsBase) is { } first)
            {
                page.Selected = first;
            }

            StartLink(row, keeper);
        }

        Activate();
    }

    /// <summary>ADM's KeePass list of one base, above this dialog.</summary>
    private async Task<KeePassEntryRef?> PickEntryAsync(KeePassDatabase database, string? currentUuid)
    {
        var tree = await _listKeePass(database);
        if (tree is null)
        {
            return null;
        }

        var picker = new KeePassPickerDialog(tree, database.Name, database.Path, () => _listKeePass(database), currentUuid) { Owner = this };
        var picked = picker.ShowDialog() == true ? picker.Selected : null;
        Activate();
        return picked;
    }

    private string? BrowseKdbx(string current)
    {
        var dialog = new OpenFileDialog { Filter = Loc.T("Settings_KdbxFilter") };
        if (!string.IsNullOrWhiteSpace(current))
        {
            try
            {
                dialog.InitialDirectory = System.IO.Path.GetDirectoryName(current);
                dialog.FileName = System.IO.Path.GetFileName(current);
            }
            catch (ArgumentException)
            {
                // Not a valid path: the dialog opens where it likes.
            }
        }

        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    /// <summary>Names of the platforms set to these Identifiants on the PSM page (as being edited).</summary>
    private IReadOnlyList<string> PlatformsUsing(string credentialId) =>
        _platformRows?.Where(r => r.Mode is PsmLoginMode.KeePass or PsmLoginMode.Keeper && r.CredentialId == credentialId).Select(r => r.Platform.Name).ToList()
        ?? (IReadOnlyList<string>)Array.Empty<string>();



    private void OnRescanKeePass(object sender, RoutedEventArgs e) => UpdateKeePassStatus();

    // ---- "Gérer…" from a platform: use the chosen Identifiants for it ----

    private PlatformRow? _linkRow;
    private bool _linkKeeper;

    private void StartLink(PlatformRow row, bool keeper)
    {
        _linkRow = row;
        _linkKeeper = keeper;
        var (band, text, button) = keeper ? (KeeperLinkBand, KeeperLinkText, KeeperLinkButton) : (KeePassLinkBand, KeePassLinkText, KeePassLinkButton);
        KeeperLinkBand.Visibility = Visibility.Collapsed;
        KeePassLinkBand.Visibility = Visibility.Collapsed;
        text.Text = Loc.F("Psm_LinkBandText", row.Platform.Name);
        button.Content = Loc.F("Psm_LinkUse", row.Platform.Name);
        band.Visibility = Visibility.Visible;
    }

    private void OnCancelLink(object sender, RoutedEventArgs e) => EndLink(backToPsm: false);

    private void OnUseForPlatform(object sender, RoutedEventArgs e)
    {
        if (_linkRow is not { } row)
        {
            return;
        }

        var page = _linkKeeper ? _keeperCredentials : _keePass;
        if (page.SelectedCredential is not { } credential)
        {
            TopWindow.Show(Loc.T("Psm_LinkPickFirst"), "ADM", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (credential.IsIncomplete)
        {
            TopWindow.Show(Loc.F(_linkKeeper ? "Keeper_CredIncomplete" : "KpCred_Incomplete", credential.Name.Trim()), "ADM",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        row.Configure(_linkKeeper ? PsmLoginMode.Keeper : PsmLoginMode.KeePass, credential.Id, string.Empty);
        EndLink(backToPsm: true);
    }

    private void EndLink(bool backToPsm)
    {
        _linkRow = null;
        KeeperLinkBand.Visibility = Visibility.Collapsed;
        KeePassLinkBand.Visibility = Visibility.Collapsed;
        if (backToPsm)
        {
            ShowPage("Psm");
        }
    }

    // ---- Keeper ----

    /// <summary>Keeper data center: always Europe (the company signs in there only).</summary>
    private static string KeeperServer => UserSettings.DefaultKeeperServer;

    private async void OnKeeperSignIn(object sender, RoutedEventArgs e)
    {
        await _keeper.SignInAsync(KeeperEmailBox.Text.Trim(), KeeperServer);
        UpdateKeeperStatus();
        Activate();
    }

    private async void OnKeeperSignOut(object sender, RoutedEventArgs e)
    {
        await _keeper.SignOutAsync();
        UpdateKeeperStatus();
    }

    private void OnKeeperForgetDevice(object sender, RoutedEventArgs e)
    {
        if (TopWindow.Show(Loc.T("Keeper_ForgetConfirm"), "ADM", MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK)
        {
            _keeper.ForgetDevice();
            UpdateKeeperStatus();
        }
    }

    /// <summary>Records of the vault for "Parcourir…" and the folders of "Toute la liste".</summary>
    private async Task<KeePassTree?> ListKeeperAsync()
    {
        var tree = await _keeper.ListAsync(KeeperEmailBox.Text.Trim(), KeeperServer);
        UpdateKeeperStatus();
        Activate();
        return tree;
    }

    /// <summary>ADM's list of the Keeper records, above this dialog.</summary>
    private async Task<KeePassEntryRef?> PickKeeperRecordAsync(KeePassDatabase vault, string? currentUid)
    {
        var tree = await ListKeeperAsync();
        if (tree is null)
        {
            return null;
        }

        var picker = new KeePassPickerDialog(tree, string.Empty, "Keeper", ListKeeperAsync, currentUid, keeper: true) { Owner = this };
        var picked = picker.ShowDialog() == true ? picker.Selected : null;
        Activate();
        return picked;
    }

    /// <summary>Green card when the vault is open, grey when closed.</summary>
    private void UpdateKeeperStatus()
    {
        var open = _keeper.IsOpen;
        string Pick(string whenOpen, string whenClosed) => open ? whenOpen : whenClosed;
        KeeperStatus.SetResourceReference(Border.BorderBrushProperty, Pick("Success", "CardBorder"));
        KeeperStatus.SetResourceReference(Border.BackgroundProperty, Pick("SuccessBandBg", "CardBg"));
        KeeperStatusBadge.SetResourceReference(Border.BackgroundProperty, Pick("SuccessPillBg", "InputBg"));
        KeeperStatusGlyph.SetResourceReference(TextBlock.ForegroundProperty, Pick("Success", "TextMuted"));
        KeeperStatusGlyph.Text = open ? "\uE73E" : "\uE72E";
        KeeperStatusTitle.Text = Loc.T(open ? "Keeper_StatusOpen" : "Keeper_StatusClosed");
        // Closed: the title alone, no text under it.
        KeeperStatusText.Text = open ? Loc.F("Keeper_StatusOpenText", _keeper.UserName, KeeperServer) : string.Empty;
        KeeperStatusText.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        KeeperSignInButton.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        KeeperSignOutButton.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        KeeperDeviceText.Text = Loc.T(_keeper.DeviceKnown ? "Keeper_DeviceApproved" : "Keeper_DeviceNew");
        KeeperForgetButton.IsEnabled = _keeper.DeviceKnown;
    }

    /// <summary>KeePass is found by ADM itself: green card when found, red card when missing.</summary>
    private void UpdateKeePassStatus()
    {
        var install = KeePassLocator.Find(_settings.KeePassExePath);
        var found = install is not null;
        string Pick(string whenFound, string whenMissing) => found ? whenFound : whenMissing;
        KeePassStatus.SetResourceReference(Border.BorderBrushProperty, Pick("Success", "Danger"));
        KeePassStatus.SetResourceReference(Border.BackgroundProperty, Pick("SuccessBandBg", "DangerBandBg"));
        KeePassStatusBadge.SetResourceReference(Border.BackgroundProperty, Pick("SuccessPillBg", "DangerPillBg"));
        KeePassStatusGlyph.SetResourceReference(TextBlock.ForegroundProperty, Pick("Success", "Danger"));
        KeePassStatusGlyph.FontFamily = new FontFamily(found ? "Segoe MDL2 Assets" : "Segoe UI");
        KeePassStatusGlyph.Text = found ? "\uE73E" : "!";
        KeePassStatusText.SetResourceReference(TextBlock.ForegroundProperty, Pick("TextMuted", "TextSoft"));
        KeePassRescanButton.Visibility = found ? Visibility.Collapsed : Visibility.Visible;
        KeePassStatusTitle.Text = install is null
            ? Loc.T("KeePass_NotFound")
            : install.Version.Length > 0 ? Loc.F("KeePass_Detected", install.Version) : Loc.T("KeePass_DetectedNoVersion");
        KeePassStatusText.Text = install is null
            ? Loc.T("KeePass_NotFoundText")
            : Loc.T(install.HasPlugin ? "KeePass_DetectedPlugin" : "KeePass_DetectedNoPlugin");
    }

    private void UpdateLinkedCount() =>
        LinkedCountText.Text = _platformRows.Count == 0 ? string.Empty : Loc.F("Psm_ConfiguredCount", _platformRows.Count(r => r.Platform.Enabled && r.IsConfigured), _platformRows.Count(r => r.Platform.Enabled));

    private void OnBrowseEntries(object sender, RoutedEventArgs e) =>
        Browse(Loc.T("Settings_EntriesFilter"), EntriesPathBox, save: true);

    private void OnDefaultEntries(object sender, RoutedEventArgs e) => EntriesPathBox.Text = AppPaths.DefaultEntriesFile;

    private void Browse(string filter, TextBox target, bool save)
    {
        FileDialog dialog = save ? new SaveFileDialog { OverwritePrompt = false } : new OpenFileDialog();
        dialog.Filter = filter;
        if (dialog.ShowDialog(this) == true)
        {
            target.Text = dialog.FileName;
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var conflicts = Shortcuts.Conflicts(_shortcuts.ToDictionary(r => r.Action, r => r.Gesture));
        if (conflicts.Count > 0)
        {
            var (gesture, actions) = conflicts[0];
            ShowPage("Shortcuts");
            TopWindow.Show(Loc.F("Raccourcis_Conflit", gesture, string.Join(", ", actions.Select(Shortcuts.Label))),
                "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        foreach (var row in _shortcuts)
        {
            Shortcuts.Set(_settings, row.Action, row.Gesture);
        }

        if (_keePass.Validate() is { } problem)
        {
            ShowPage("KeePass");
            _keePass.Selected = problem.Item;
            TopWindow.Show(problem.Message, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_keeperCredentials.Validate() is { } keeperProblem)
        {
            ShowPage("Keeper");
            _keeperCredentials.Selected = keeperProblem.Item;
            TopWindow.Show(keeperProblem.Message, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _variablesResult.Clear();
        _variablesResult.AddRange(_variables);
        ApplyFields();
        _keePass.Apply(_settings);
        _keeperCredentials.Apply(_settings);
        _settings.UnlinkMissingCredentials();
        foreach (var row in PlatformList.Items.OfType<PlatformRow>())
        {
            var linked = row.Mode is PsmLoginMode.KeePass or PsmLoginMode.Keeper;
            var credentialId = linked && _settings.FindAnyCredential(row.CredentialId) is not null ? row.CredentialId : null;
            var mode = linked && credentialId is null ? PsmLoginMode.None : row.Mode;
            if (mode == PsmLoginMode.None && _settings.LoginModeOf(row.Platform.Id) == PsmLoginMode.None)
            {
                continue;
            }

            _settings.SetLoginMode(row.Platform.Id, mode, credentialId, row.ManualLogin);
        }

        DialogResult = true;
    }

    /// <summary>Set by "Voir le journal": the main window opens the Journal tab once Settings is closed.</summary>
    public bool OpenJournalAsked { get; private set; }

    private void LoadJournalPage()
    {
        var level = _settings.EffectiveLogLevel(_workspace.ItConfig);
        LevelDebug.IsChecked = level == AdmLogLevel.Debug;
        LevelInfo.IsChecked = level != AdmLogLevel.Debug;
        JournalFolderBox.Text = AdmLog.Folder;
        RetentionText.Text = Loc.F("Journal_Retention", AdmLog.RetentionDays);
        var today = LogReader.ReadDay(DateTime.Today);
        int Count(AdmLogLevel l) => today.Count(r => r.Level == l);
        SummaryErrors.Text = Loc.F("Journal_Errors", Count(AdmLogLevel.Error));
        SummaryWarnings.Text = Loc.F("Journal_Warnings", Count(AdmLogLevel.Warn));
        SummaryInfos.Text = Loc.F("Journal_Infos", Count(AdmLogLevel.Info));
        SummaryDebugs.Text = Loc.F("Journal_Debugs", Count(AdmLogLevel.Debug));
        SummaryLastError.Text = today.LastOrDefault(r => r.Level == AdmLogLevel.Error) is { } last
            ? Loc.F("Journal_LastError", last.Time.ToString("HH:mm", System.Globalization.CultureInfo.CurrentCulture), last.Category, last.Message)
            : Loc.T("Journal_NoErrorToday");
    }

    private void LoadAboutPage()
    {
        AboutVersion.Text = $"ADM {AppInfo.Version}";
        AboutBuild.Text = AppInfo.BuildDate is { } date
            ? Loc.F("About_BuildLine", AppInfo.Channel, date.ToString("g", System.Globalization.CultureInfo.CurrentCulture))
            : AppInfo.Channel;
        AboutSections.ItemsSource = Diagnostics.Sections(_workspace, _settings, _keeper.IsOpen);
        AboutSupport.Text = Loc.T("About_PrivacyHint");
    }

    private void OnShowJournal(object sender, RoutedEventArgs e)
    {
        OpenJournalAsked = true;
        OnOk(sender, e);
        if (DialogResult != true)
        {
            OpenJournalAsked = false;
        }
    }

    private void OnOpenLogFolder(object sender, RoutedEventArgs e) => JournalTabViewModel.OpenFolder();

    private void OnCopyDiagnostics(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(Diagnostics.Build(_workspace, _settings, _keeper.IsOpen));
            AboutCopied.Visibility = Visibility.Visible;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Clipboard busy (another program): try again.
        }
    }

    private void OnLicences(object sender, RoutedEventArgs e) =>
        TopWindow.Show(Loc.T("About_LicencesText"), Loc.T("About_Licences"), MessageBoxButton.OK, MessageBoxImage.Information);

    private sealed class ShortcutRow : INotifyPropertyChanged
    {
        private string _gesture;

        public ShortcutRow(ShortcutAction action, string gesture)
        {
            Action = action;
            _gesture = gesture;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ShortcutAction Action { get; }

        public string Label => Shortcuts.Label(Action);

        public string Gesture
        {
            get => _gesture;
            set
            {
                _gesture = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Gesture)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));
            }
        }

        public string Display => _gesture.Length == 0 ? Loc.T("Raccourcis_Aucun") : _gesture;
    }

    /// <summary>
    /// A platform on the "Connexion PSM" page: the method (KeePass Identifiants, Saisie manuelle,
    /// PVWA, or nothing yet = orange), shown on one compact line and changed with "Configurer…".
    /// </summary>
    private sealed class PlatformRow : INotifyPropertyChanged
    {
        private readonly Func<string?, string?> _credentialName;
        private PsmLoginMode _mode;
        private string? _credentialId;
        private string _manualLogin;

        public PlatformRow(Platform platform, PsmLoginMode mode, string? credentialId, string? manualLogin, Func<string?, string?> credentialName)
        {
            Platform = platform;
            _credentialName = credentialName;
            _mode = mode;
            _credentialId = mode is PsmLoginMode.KeePass or PsmLoginMode.Keeper ? credentialId : null;
            _manualLogin = mode == PsmLoginMode.Manual ? manualLogin ?? string.Empty : string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler? StateChanged;

        public Platform Platform { get; }

        public PsmLoginMode Mode => _mode;

        public string? CredentialId => _credentialId;

        public string ManualLogin => _manualLogin;

        private PsmMethod? Method => PsmMethodDialog.MethodOf(_mode);

        private string? CredentialName => _credentialName(_credentialId);

        /// <summary>"Linked", "Manual", "Pvwa" or "ToConfigure": drives the colors of the row.</summary>
        public string State => !Platform.Enabled ? "Disabled" : _mode switch
        {
            PsmLoginMode.Manual => "Manual",
            PsmLoginMode.Pvwa => "Pvwa",
            PsmLoginMode.KeePass or PsmLoginMode.Keeper when CredentialName is not null => "Linked",
            _ => "ToConfigure",
        };

        public bool IsConfigured => State != "ToConfigure";

        /// <summary>PSM, PSMP and Privilege Cloud platforms get a login; a PVWA platform has nothing to set, a disabled one is greyed.</summary>
        public bool CanConfigure => Platform.Enabled && !Platform.IsPvwa;

        /// <summary>"kind : psm" under the name, as in adm-config.json.</summary>
        public string KindText => "kind : " + System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(Platform.Kind.ToString());

        /// <summary>Host shown next to the name: the PSM, the PSMP, or the PVWA.</summary>
        public string HostText => Platform.Kind switch
        {
            PlatformKind.Psmp => Platform.SshHost,
            PlatformKind.Pvwa => Uri.TryCreate(Platform.PvwaUrl, UriKind.Absolute, out var url) ? url.Host : Platform.PvwaUrl,
            _ => Platform.PsmHost,
        };

        /// <summary>Something would be lost by switching method.</summary>
        public bool HasConfiguration => _credentialId is not null || _manualLogin.Trim().Length > 0;

        public string PillText => State switch
        {
            "Linked" => Loc.T("Psm_Linked"),
            "Manual" or "Pvwa" => Loc.T("PsmM_Ready"),
            "Disabled" => Loc.T("Platform_DisabledPill"),
            _ => Loc.T("Psm_ToConfigure"),
        };

        public string MethodName => !Platform.Enabled ? KindText
            : Platform.Kind == PlatformKind.Psmp && Method is { } vault ? Loc.F("PsmM_VaultLogin", PsmMethodDialog.NameOf(vault))
            : Method is { } m ? PsmMethodDialog.NameOf(m) : Loc.T("PsmM_NoMethod");

        public string Detail => State switch
        {
            "Linked" => Loc.F("PsmM_CredentialDetail", CredentialName),
            "Manual" => Loc.F("PsmM_ManualDetail", _manualLogin),
            "Pvwa" => Loc.T("PsmM_PvwaDetail"),
            "Disabled" => Loc.T("Platform_DisabledDetail"),
            _ => Loc.T(Platform.Kind == PlatformKind.Psmp ? "PsmM_NoneDetailPsmp" : "PsmM_NoneDetail"),
        };

        /// <summary>Icon of the method; a "+" in a dashed orange square when nothing is chosen.</summary>
        public string Glyph => Method is { } m ? PsmMethodDialog.GlyphOf(m) : "\uE710";

        public Brush BadgeFg => Method is { } m ? PsmMethodDialog.ColorsOf(m).Fg : Brushes.Transparent;

        public Brush BadgeBg => Method is { } m ? PsmMethodDialog.ColorsOf(m).Bg : Brushes.Transparent;

        public void Configure(PsmLoginMode mode, string? credentialId, string manualLogin)
        {
            _mode = mode is PsmLoginMode.KeePass or PsmLoginMode.Keeper && credentialId is null ? PsmLoginMode.None : mode;
            _credentialId = _mode is PsmLoginMode.KeePass or PsmLoginMode.Keeper ? credentialId : null;
            _manualLogin = _mode == PsmLoginMode.Manual ? manualLogin : string.Empty;
            RefreshCredential();
        }

        /// <summary>Identifiants renamed or deleted on the KeePass page.</summary>
        public void RefreshCredential()
        {
            foreach (var name in new[] { nameof(Mode), nameof(CredentialId), nameof(ManualLogin), nameof(State), nameof(PillText), nameof(MethodName), nameof(Detail), nameof(Glyph), nameof(BadgeFg), nameof(BadgeBg) })
            {
                Changed(name);
            }

            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Changed([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
