using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Adm.App.Controls;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.Views;

public partial class FolderDialog : Window
{
    private readonly FolderEntry _folder;
    private readonly List<FieldRow> _fields;
    private readonly Workspace _workspace;
    private readonly RdpSettingsViewModel _rdp;
    private readonly AppearanceViewModel? _appearance;
    private RdpOptions? _rdpOptions;

    public FolderDialog(FolderEntry folder, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass)
    {
        InitializeComponent();
        WindowBar.UseAsHeader(this, TitleHeader);
        _folder = folder;
        _workspace = workspace;
        _rdpOptions = folder.DefaultRdpOptions;
        _rdp = new RdpSettingsViewModel(folder.DefaultRdpOptions, () => ChoiceLists.InheritedRdp(_workspace, SelectedParentId), o => _rdpOptions = o);
        Title = string.IsNullOrEmpty(folder.Name) ? Loc.T("Nouveau_Dossier") : Loc.F("Folder_EditTitle", folder.Name);

        _fields = folder.CustomFields.Select((f, i) => new FieldRow(i + 1, f.Title, f.Value)).ToList();
        FieldList.ItemsSource = _fields;
        RefreshAddField();

        NameBox.Text = folder.Name;
        _types = FolderTypeChoice.All.Select(c => new TypeRow(c.Type, c.Label)).ToList();
        TypeBox.ItemsSource = _types;
        TypeBox.SelectedItem = _types.First(c => c.Type == folder.FolderType);
        HeaderPath.Text = folder.ParentId is { } parentId ? workspace.FolderPath(parentId).Replace("\\", " › ", StringComparison.Ordinal) : Loc.T("Common_Root");
        FavoriteToggle.IsChecked = folder.IsFavorite;
        _appearance = new AppearanceViewModel(EntryIcons.Kind(folder.FolderType), folder.Color,
            () => EntryIcons.DefaultColor(_appearance?.Kind ?? EntryIcons.Folder), _ => UpdateHeaderIcon())
        {
            Colors = new EntryColorsViewModel(folder, workspace),
        };
        HeaderIcon.DataContext = _appearance;
        AppearanceView.DataContext = _appearance;
        UpdateHeaderIcon();
        HeaderInfo.Text = ContentInfo(workspace, folder.Id);
        FillPlatforms(folder.PlatformId);
        SshAccountBox.Text = folder.SshAccount;
        DescriptionBox.Text = folder.Description;
        RdpPanel.DataContext = _rdp;
        _credentials = new CredentialsViewModel(folder.Credentials, isFolder: true, () => _workspace.InheritedCredentials(SelectedParentId), personal, keePass);
        CredentialsPanel.DataContext = _credentials;

        SupportAccountBox.ItemsSource = workspace.AccountVariables(VariableSystem.Windows).Select(v => new AccountChoice(v.Token, v.Value)).ToList();
        SupportAccountBox.Text = folder.SupportAccount;
        VSphereAccountBox.ItemsSource = SupportAccountBox.ItemsSource;
        VSphereAccountBox.Text = folder.VSphereAccount;
        ShowSections();
        // The "$DOMAIN_NAME$ = …" explanation of the type: on hover of the closed picker only.
        FolderPopup.Opened += (_, _) => ToolTipService.SetIsEnabled(FolderToggle, false);
        FolderPopup.Closed += (_, _) => ToolTipService.SetIsEnabled(FolderToggle, true);
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            RefreshSupportSearch();
        };
        EventHandler refresh = (_, _) => RefreshSupportSearch();
        SupportAccountSearch.StateChanged += refresh;
        Closed += (_, _) => SupportAccountSearch.StateChanged -= refresh;
        PlatformBox.SelectionChanged += (_, _) => RefreshSupportSearch();
    }

    /// <summary>"12 entrées · 3 sous-dossiers" in the header (nothing for a new folder).</summary>
    private static string ContentInfo(Workspace workspace, Guid folderId)
    {
        if (workspace.Find(folderId) is null)
        {
            return string.Empty;
        }

        var all = workspace.Data.Entries;
        var inside = new HashSet<Guid> { folderId };
        bool added;
        do
        {
            added = false;
            foreach (var folder in all.OfType<FolderEntry>())
            {
                if (folder.ParentId is { } parent && inside.Contains(parent) && inside.Add(folder.Id))
                {
                    added = true;
                }
            }
        }
        while (added);

        var sessions = all.Count(e => e is not FolderEntry && e.ParentId is { } p && inside.Contains(p));
        return Loc.F("Folder_ContentInfo", sessions, inside.Count - 1);
    }

    private readonly CredentialsViewModel _credentials;

    /// <summary>The folder's parent: it is changed by drag and drop or "Déplacer…", not here.</summary>
    private Guid? SelectedParentId => _folder.ParentId;

    /// <summary>Platform list; its first item removes the folder's own platform ("Aucune : hériter de …").</summary>
    private void FillPlatforms(string? selectedId)
    {
        var platforms = ChoiceLists.ForFolder(_workspace, SelectedParentId);
        PlatformBox.ItemsSource = platforms;
        PlatformBox.SelectedItem = platforms.FirstOrDefault(c => c.Id == selectedId) ?? platforms[0];
    }

    /// <summary>Domain searched by the loupe: this folder's name for a Domain folder, else the Domain folder above.</summary>
    private string SupportSearchDomain => SelectedType == FolderType.Domain
        ? NameBox.Text.Trim()
        : SupportAccountSearch.FolderDomain(_workspace, SelectedParentId);

    /// <summary>Platform the folder gives its entries (its own or the one above) uses "PVWA (SSO)".</summary>
    private bool SupportSearchPvwa(out string? pvwaUrl)
    {
        var id = (PlatformBox.SelectedItem as PlatformChoice)?.Id;
        var platform = id is not null ? _workspace.ItConfig.Platforms.FirstOrDefault(p => p.Id == id) : _workspace.InheritedPlatform(SelectedParentId).Platform;
        pvwaUrl = platform?.PvwaUrl;
        return platform is not null && SupportAccountSearch.IsPvwaPlatform(platform.Id);
    }

    private void RefreshSupportSearch()
    {
        SupportSearchButton.Opacity = SupportAccountSearch.IsConnected() || SupportSearchPvwa(out _) ? 1 : 0.45;
        SupportSearchButton.ToolTip = SupportAccountSearch.ToolTip(SupportSearchDomain, SupportSearchPvwa(out _));
    }

    private void OnSupportSearchTip(object sender, System.Windows.Controls.ToolTipEventArgs e) =>
        SupportSearchButton.ToolTip = SupportAccountSearch.ToolTip(SupportSearchDomain, SupportSearchPvwa(out _));

    private async void OnSearchSupport(object sender, RoutedEventArgs e)
    {
        var pvwa = SupportSearchPvwa(out var url);
        var pick = await SupportAccountSearch.PickAsync(this, SupportSearchDomain, SupportAccountBox.Text, pvwa, url);
        RefreshSupportSearch();
        if (pick is not null)
        {
            SupportAccountBox.Text = pick.Value;
        }
    }

    private readonly List<TypeRow> _types;

    private FolderType SelectedType => (TypeBox?.SelectedItem as TypeRow)?.Type ?? FolderType.Folder;

    private void OnTypeOrNameChanged(object sender, EventArgs e)
    {
        if (FolderToggle is null || _fields is null)
        {
            return;
        }

        if (_appearance is not null)
        {
            _appearance.Kind = EntryIcons.Kind(SelectedType);
        }

        UpdateHeaderIcon();
        ShowSections();
        var prefix = Workspace.Prefix(SelectedType);
        var name = NameBox.Text.Trim();
        FolderToggle.ToolTip = Loc.F("Folder_TypeHint", prefix, name);
        foreach (var field in _fields)
        {
            field.Prefix = prefix;
        }
    }

    /// <summary>A vSphere folder shows only its "vSphere" section; the other types Windows and Linux only.</summary>
    private void ShowSections()
    {
        if (VSphereSection is null)
        {
            return;
        }

        var vSphere = SelectedType == FolderType.VSphere;
        var classic = vSphere ? Visibility.Collapsed : Visibility.Visible;
        var own = vSphere ? Visibility.Visible : Visibility.Collapsed;
        WindowsSection.Visibility = WindowsRow.Visibility = LinuxSection.Visibility = LinuxRow.Visibility = classic;
        VSphereSection.Visibility = VSphereRow.Visibility = VSphereHint.Visibility = own;
    }

    /// <summary>Click on the header icon: opens the "Apparence" page.</summary>
    private void OnOpenAppearance(object? sender, EventArgs e) => Tabs.SelectedItem = AppearanceTab;

    /// <summary>The "Folder" field and the header follow the folder type and the color as they change.</summary>
    private void UpdateHeaderIcon()
    {
        if (FolderPickerIcon is null || _appearance is null || _types is null)
        {
            return;
        }

        var kind = EntryIcons.Kind(SelectedType);
        var color = _appearance.Color is { Length: > 0 } chosen ? chosen : EntryIcons.DefaultColor(kind);
        FolderPickerIcon.Kind = kind;
        FolderPickerIcon.Color = ThemeManager.Brush(ThemeManager.Adapt(color));
        var typeLabel = (TypeBox.SelectedItem as TypeRow)?.Label ?? string.Empty;
        FolderPickerText.Text = typeLabel;
        // The type list shows each type's icon in the chosen color.
        foreach (var row in _types)
        {
            row.Color = ThemeManager.Adapt(_appearance.Color is { Length: > 0 } c ? c : EntryIcons.DefaultColor(row.Kind));
        }
    }

    /// <summary>Values as the entries of this folder see them (saved state: edits apply on OK).</summary>
    private void OnShowVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_workspace, _workspace.Find(_folder.Id) is null ? SelectedParentId : _folder.Id, withFolderContext: true) { Owner = this }.ShowDialog();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        if (name.Length == 0)
        {
            TopWindow.Show(Loc.T("Folder_NameRequired"), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_credentials.Validate() is { } credentialsError)
        {
            TopWindow.Show(credentialsError, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var vSphere = SelectedType == FolderType.VSphere;
        var sshAccount = vSphere ? string.Empty : SshAccountBox.Text.Trim();
        if (sshAccount.Length > 0 && !sshAccount.Contains('$') && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(sshAccount))
        {
            TopWindow.Show(Loc.F("Problem_BadSshAccount", sshAccount), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // A custom field with a value needs a name: it is how the field is recognised in the variable lists.
        foreach (var field in _fields)
        {
            field.IsMissingName = field.Value.Trim().Length > 0 && field.Title.Trim().Length == 0;
        }

        if (_fields.FirstOrDefault(f => f.IsMissingName) is { } unnamed)
        {
            Tabs.SelectedItem = FieldsTab;
            TopWindow.Show(Loc.F("Folder_FieldNameRequired", unnamed.Number), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _folder.Name = name;
        _folder.FolderType = SelectedType;
        _folder.Icon = null;
        _folder.IsFavorite = FavoriteToggle.IsChecked == true;
        _folder.Color = _appearance?.Color ?? string.Empty;
        _folder.PlatformId = (PlatformBox.SelectedItem as PlatformChoice)?.Id;
        // Only the sections shown are kept: a vSphere folder gives no Windows/Linux account, the others no vSphere account.
        _folder.SupportAccount = vSphere ? string.Empty : SupportAccountBox.Text.Trim();
        _folder.SshAccount = sshAccount;
        _folder.VSphereAccount = vSphere ? VSphereAccountBox.Text.Trim() : string.Empty;
        _folder.CustomFields = _fields.Select(f => new CustomField { Title = f.Title.Trim(), Value = f.Value }).ToList();
        _folder.Description = DescriptionBox.Text;
        _folder.DefaultRdpOptions = _rdpOptions;
        // "From the parent folder" is stored as no credentials.
        _folder.Credentials = _credentials.Mode == CredentialMode.Inherited ? null : _credentials.ToSettings();
        DialogResult = true;
    }

    /// <summary>A folder type in the list, with its icon in the folder's current color.</summary>
    private sealed class TypeRow : INotifyPropertyChanged
    {
        private string _color;

        public TypeRow(FolderType type, string label)
        {
            Type = type;
            Label = label;
            Kind = EntryIcons.Kind(type);
            _color = ThemeManager.Adapt(EntryIcons.DefaultColor(Kind));
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public FolderType Type { get; }

        public string Label { get; }

        public string Kind { get; }

        public string Color
        {
            get => _color;
            set
            {
                if (_color != value)
                {
                    _color = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Color)));
                }
            }
        }
    }

    /// <summary>"Ajouter un champ": shows the first unused field (5 at most).</summary>
    private void OnAddField(object sender, RoutedEventArgs e)
    {
        if (_fields.FirstOrDefault(f => !f.IsShown) is { } field)
        {
            field.IsShown = true;
        }

        RefreshAddField();
    }

    /// <summary>Delete (hover): empties the field and hides it; the others keep their number.</summary>
    private void OnDeleteField(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: FieldRow field })
        {
            field.Title = string.Empty;
            field.Value = string.Empty;
            field.IsShown = false;
            RefreshAddField();
        }
    }

    private void RefreshAddField() =>
        AddFieldButton.Visibility = _fields.Any(f => !f.IsShown) ? Visibility.Visible : Visibility.Collapsed;

    private sealed class FieldRow : INotifyPropertyChanged
    {
        private string _prefix = "FOLDER";
        private string _title;
        private string _value;
        private bool _shown;
        private bool _missingName;

        public FieldRow(int number, string title, string value)
        {
            Number = number;
            _title = title;
            _value = value;
            _shown = title.Length > 0 || value.Length > 0;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Number { get; }

        public string NumberLabel => $"#{Number}";

        public string Title
        {
            get => _title;
            set
            {
                _title = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
                if (_missingName && value.Trim().Length > 0)
                {
                    IsMissingName = false;
                }
            }
        }

        /// <summary>True after OK was refused because this line has a value but no name.</summary>
        public bool IsMissingName
        {
            get => _missingName;
            set
            {
                _missingName = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsMissingName)));
            }
        }

        public string Value
        {
            get => _value;
            set
            {
                _value = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }

        public bool IsShown
        {
            get => _shown;
            set
            {
                _shown = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RowVisibility)));
            }
        }

        public Visibility RowVisibility => _shown ? Visibility.Visible : Visibility.Collapsed;

        public string Prefix
        {
            set
            {
                _prefix = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Usage)));
            }
        }

        /// <summary>Tooltip of the line: the variables that give this value.</summary>
        public string Usage => Loc.F("Folder_FieldUsage", Number, _prefix);
    }
}
