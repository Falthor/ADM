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
    private readonly Func<UserSettings, Task<BridgeEntry?>> _pickKeePassEntry;
    private readonly Workspace _workspace;
    private readonly List<PlatformRow> _platformRows;

    /// <param name="variables">Copy of the user's variables, replaced in place on OK.</param>
    public SettingsDialog(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<UserSettings, Task<BridgeEntry?>> pickKeePassEntry)
    {
        InitializeComponent();
        _settings = settings;
        _variablesResult = variables;
        _variables = new ObservableCollection<UserVariable>(variables.Select(v => v.Clone()).OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase));
        VariablesGrid.ItemsSource = _variables;
        _pickKeePassEntry = pickKeePassEntry;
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
            .Select(p => new PlatformRow(p, settings.PlatformCredentials.GetValueOrDefault(p.Id), settings.PlatformManualLogins.GetValueOrDefault(p.Id)))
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

    private async void OnPickEntry(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: PlatformRow row } button)
        {
            return;
        }

        ApplyFields();
        button.IsEnabled = false;
        try
        {
            var picked = await _pickKeePassEntry(_settings);
            if (picked is not null)
            {
                row.Entry = new KeePassEntryRef(picked.UuidHex, picked.Path);
            }
        }
        finally
        {
            button.IsEnabled = true;
            Activate();
        }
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
            if (row.Entry is null)
            {
                _settings.PlatformCredentials.Remove(row.Platform.Id);
            }
            else
            {
                _settings.PlatformCredentials[row.Platform.Id] = row.Entry;
            }

            // The KeePass entry stays saved in manual mode, so switching back keeps it.
            if (row.IsManual)
            {
                _settings.PlatformManualLogins[row.Platform.Id] = row.ManualLogin.Trim();
            }
            else
            {
                _settings.PlatformManualLogins.Remove(row.Platform.Id);
            }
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

    /// <summary>A platform on the "Connexion PSM" page: KeePass entry, or login typed by hand.</summary>
    private sealed class PlatformRow : INotifyPropertyChanged
    {
        private KeePassEntryRef? _entry;
        private bool _isManual;
        private string _manualLogin;

        public PlatformRow(Platform platform, KeePassEntryRef? entry, string? manualLogin)
        {
            Platform = platform;
            _entry = entry;
            _isManual = manualLogin is not null;
            _manualLogin = manualLogin ?? string.Empty;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler? StateChanged;

        public Platform Platform { get; }

        public KeePassEntryRef? Entry
        {
            get => _entry;
            set
            {
                _entry = value;
                Changed();
                Changed(nameof(EntryPath));
                Changed(nameof(IsLinked));
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>"Saisie manuelle": login saved here, password asked at connection time.</summary>
        public bool IsManual
        {
            get => _isManual;
            set
            {
                if (_isManual == value)
                {
                    return;
                }

                _isManual = value;
                Changed();
                Changed(nameof(IsKeePassMode));
                Changed(nameof(IsLinked));
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public bool IsKeePassMode
        {
            get => !_isManual;
            set => IsManual = !value;
        }

        public string ManualLogin
        {
            get => _manualLogin;
            set
            {
                _manualLogin = value ?? string.Empty;
                Changed();
            }
        }

        /// <summary>Radio group of this row's two modes.</summary>
        public string ModeGroup => "psm-mode-" + Platform.Id;

        /// <summary>KeePass mode with an entry chosen (green band).</summary>
        public bool IsLinked => !_isManual && _entry is not null;

        /// <summary>Ready to connect: KeePass entry chosen, or manual entry.</summary>
        public bool IsConfigured => _isManual || _entry is not null;

        /// <summary>Where the entry is in KeePass, with " › " between groups.</summary>
        public string EntryPath => _entry is null ? string.Empty : _entry.Path.Replace("\\", " › ", StringComparison.Ordinal);

        private void Changed([CallerMemberName] string? name = null) =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
