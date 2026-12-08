using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Storage;
using Microsoft.Win32;
using Adm.Core.Localization;

namespace Adm.App.Views;

public partial class SettingsDialog : Window
{
    private readonly UserSettings _settings;
    private readonly List<UserVariable> _variablesResult;
    private readonly ObservableCollection<UserVariable> _variables;
    private readonly Func<UserSettings, Task<KeePassTree?>> _listKeePass;
    private readonly Workspace _workspace;
    private readonly List<PlatformRow> _platformRows;

    /// <param name="variables">Copy of the user's variables, replaced in place on OK.</param>
    public SettingsDialog(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<UserSettings, Task<KeePassTree?>> listKeePass)
    {
        InitializeComponent();
        _settings = settings;
        _variablesResult = variables;
        _variables = new ObservableCollection<UserVariable>(variables.Select(v => v.Clone()).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase));
        VariablesGrid.ItemsSource = _variables;
        _listKeePass = listKeePass;
        _workspace = workspace;

        KeePassPathBox.Text = settings.KeePassPath;
        UpdateKeePassStatus();
        EntriesPathBox.Text = string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath;
        ConfigPathText.Text = Loc.F("Settings_ItConfigPath", AppPaths.ItConfigFile);

        PersonalUserBox.Text = settings.PersonalCredentials.UserName;
        var personalPassword = Secrets.Unprotect(settings.PersonalCredentials.ProtectedPassword);
        _personalPasswordUnreadable = personalPassword is null;
        PersonalPasswordBox.Password = personalPassword ?? string.Empty;
        PersonalUnreadableText.Visibility = _personalPasswordUnreadable ? Visibility.Visible : Visibility.Collapsed;

        _platformRows = workspace.Platforms
            .Select(p => new PlatformRow(p, settings.LoginModeOf(p.Id), settings.PlatformCredentials.GetValueOrDefault(p.Id), settings.PlatformManualLogins.GetValueOrDefault(p.Id)))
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
            (Themes.System, "Theme_System", new LinearGradientBrush(new GradientStopCollection
            {
                new(ThemeManager.Color("#F3F3F3"), 0), new(ThemeManager.Color("#F3F3F3"), 0.5),
                new(ThemeManager.Color("#202020"), 0.5), new(ThemeManager.Color("#202020"), 1),
            }, new Point(0, 0), new Point(1, 1))),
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
        foreach (var item in MenuList.Items.OfType<ListBoxItem>())
        {
            if (item.Tag is string pageName && FindName(pageName) is FrameworkElement page)
            {
                page.Visibility = pageName == selected ? Visibility.Visible : Visibility.Collapsed;
            }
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
            && MessageBox.Show(this, Loc.F("Settings_DeleteVariable", variable.Token),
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
        _settings.Language = (LanguageBox.SelectedItem as LanguageChoice)?.Code ?? Loc.Automatic;
        _settings.KeePassPath = KeePassPathBox.Text.Trim();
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

    /// <summary>Keepass ⇄ Manual: what the other method had configured is removed, after confirmation.</summary>
    private void OnMethodChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox { Tag: PlatformRow row } combo || combo.SelectedIndex < 0 || combo.SelectedIndex == row.MethodIndex)
        {
            return;
        }

        var toManual = combo.SelectedIndex == 1;
        if (row.HasConfiguration
            && MessageBox.Show(this, Loc.F(toManual ? "Psm_SwitchToManual" : "Psm_SwitchToKeePass", row.Platform.Name), "ADM",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
        {
            combo.SelectedIndex = row.MethodIndex;
            return;
        }

        row.SwitchMethod(toManual);
    }

    /// <summary>Keepass > Configurer… : a specific entry (Parcourir…) or the list at each connection.</summary>
    private void OnConfigureKeePass(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlatformRow row })
        {
            return;
        }

        ApplyFields();
        KeePassConfigDialog? dialog = null;
        dialog = new KeePassConfigDialog(row.Platform.Name, row.Mode, row.Entry, async uuid =>
        {
            var tree = await _listKeePass(_settings);
            if (tree is null)
            {
                return null;
            }

            var picker = new KeePassPickerDialog(tree, row.Platform.Name, _settings.KeePassPath, () => _listKeePass(_settings), uuid) { Owner = dialog };
            return picker.ShowDialog() == true ? picker.Selected : null;
        })
        { Owner = this };
        if (dialog.ShowDialog() == true)
        {
            row.Configure(dialog.Mode, dialog.Entry);
        }

        Activate();
    }

    private void OnBrowseKeePass(object sender, RoutedEventArgs e) =>
        Browse(Loc.T("Settings_KdbxFilter"), KeePassPathBox, save: false);

    private void OnRescanKeePass(object sender, RoutedEventArgs e) => UpdateKeePassStatus();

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
        LinkedCountText.Text = _platformRows.Count == 0 ? string.Empty : Loc.F("Psm_ConfiguredCount", _platformRows.Count(r => r.IsConfigured), _platformRows.Count);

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
            MessageBox.Show(this, Loc.F("Raccourcis_Conflit", gesture, string.Join(", ", actions.Select(Shortcuts.Label))),
                "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        foreach (var row in _shortcuts)
        {
            Shortcuts.Set(_settings, row.Action, row.Gesture);
        }

        _variablesResult.Clear();
        _variablesResult.AddRange(_variables);
        ApplyFields();
        foreach (var row in PlatformList.Items.OfType<PlatformRow>())
        {
            _settings.SetLoginMode(row.Platform.Id, row.Mode, row.Entry, row.ManualLogin.Trim());
        }

        DialogResult = true;
    }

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
    /// A platform on the "Connexion PSM" page. Method Keepass (a specific entry, or the list at
    /// each connection; not configured yet = orange) or Manual (login saved, password asked).
    /// </summary>
    private sealed class PlatformRow : INotifyPropertyChanged
    {
        private PsmLoginMode _mode;
        private KeePassEntryRef? _entry;
        private string _manualLogin;

        public PlatformRow(Platform platform, PsmLoginMode mode, KeePassEntryRef? entry, string? manualLogin)
        {
            Platform = platform;
            _mode = mode;
            _entry = mode == PsmLoginMode.KeePass ? entry : null;
            _manualLogin = mode == PsmLoginMode.Manual ? manualLogin ?? string.Empty : string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler? StateChanged;

        public Platform Platform { get; }

        /// <summary>None means "Keepass, not configured yet".</summary>
        public PsmLoginMode Mode => _mode;

        public KeePassEntryRef? Entry => _entry;

        /// <summary>0 = Keepass, 1 = Manual (the "Méthode" list).</summary>
        public int MethodIndex => _mode == PsmLoginMode.Manual ? 1 : 0;

        /// <summary>"Linked", "List", "ToConfigure" or "Manual": drives the colors of the row.</summary>
        public string State => _mode switch
        {
            PsmLoginMode.Manual => "Manual",
            PsmLoginMode.KeePassList => "List",
            PsmLoginMode.KeePass when _entry is not null => "Linked",
            _ => "ToConfigure",
        };

        public bool IsConfigured => State != "ToConfigure";

        /// <summary>Something would be lost by switching method.</summary>
        public bool HasConfiguration => _mode is PsmLoginMode.KeePassList || _entry is not null || _manualLogin.Trim().Length > 0;

        public string EntryLabel => _mode == PsmLoginMode.KeePassList
            ? Loc.T("Psm_ListEachTimeText")
            : _entry is null ? string.Empty : Loc.F("Psm_LinkedEntry", _entry.Path.Replace("\\", " › ", StringComparison.Ordinal));

        public string ManualLogin
        {
            get => _manualLogin;
            set
            {
                _manualLogin = value ?? string.Empty;
                Changed();
            }
        }

        /// <summary>Changes the method and forgets what the other one had.</summary>
        public void SwitchMethod(bool toManual)
        {
            _mode = toManual ? PsmLoginMode.Manual : PsmLoginMode.None;
            _entry = null;
            _manualLogin = string.Empty;
            ChangedAll();
        }

        public void Configure(PsmLoginMode mode, KeePassEntryRef? entry)
        {
            _mode = mode == PsmLoginMode.KeePass && entry is null ? PsmLoginMode.None : mode;
            _entry = mode == PsmLoginMode.KeePass ? entry : null;
            ChangedAll();
        }

        private void ChangedAll()
        {
            Changed(nameof(Mode));
            Changed(nameof(Entry));
            Changed(nameof(MethodIndex));
            Changed(nameof(State));
            Changed(nameof(EntryLabel));
            Changed(nameof(ManualLogin));
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Changed([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
