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
            () => EntryIcons.DefaultColor(_appearance?.Kind ?? EntryIcons.Folder), () => null, _ => UpdateHeaderIcon(), isFolder: true);
        HeaderIcon.DataContext = _appearance;
        AppearanceView.DataContext = _appearance;
        UpdateHeaderIcon();
        HeaderInfo.Text = ContentInfo(workspace, folder.Id);
        FillPlatforms(folder.PlatformId);
        SupportAccountBox.Text = folder.SupportAccount;
        SshAccountBox.Text = folder.SshAccount;
        DescriptionBox.Text = folder.Description;
        RdpPanel.DataContext = _rdp;
        _credentials = new CredentialsViewModel(folder.Credentials, isFolder: true, () => _workspace.InheritedCredentials(SelectedParentId), personal, keePass);
        CredentialsPanel.DataContext = _credentials;

        Loaded += (_, _) =>
        {
            NameBox.Focus();
            RefreshSummary();
        };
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

    private void OnTabChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Tabs) && Tabs.SelectedIndex == 0)
        {
            RefreshSummary();
        }
    }

    /// <summary>One line per advanced page on the General page: what is set, without opening it.</summary>
    private void RefreshSummary()
    {
        if (_fields is null || _credentials is null || SummaryFields is null)
        {
            return;
        }

        var filled = _fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).ToList();
        SummaryFields.Text = filled.Count == 0
            ? Loc.F("Folder_FieldsNone", _fields.Count)
            : Loc.F("Folder_FieldsSummary", filled.Count, _fields.Count, string.Join(", ", filled.Take(2).Select(f => $"$CUSTOM_FIELD{f.Number}$ = {f.Value}")));
        SummaryCredentials.Text = _credentials.Mode switch
        {
            CredentialMode.Inherited => Loc.T("Cred_FromParent"),
            CredentialMode.LoginPassword => Loc.T("Cred_LoginPassword"),
            CredentialMode.Personal => Loc.T("Cred_Personal"),
            _ => Loc.T("Cred_KeePass"),
        };
        if (_rdpOptions is not { } rdp)
        {
            SummaryRdp.Text = _rdp.InheritLabel;
        }
        else
        {
            var on = new List<string>();
            if (rdp.StartFullScreen) on.Add(Loc.T("Plein_Ecran_A_L_Ouverture"));
            if (rdp.AutoResize) on.Add(Loc.T("Adapter_La_Resolution_A_La_Taille"));
            if (rdp.RedirectClipboard) on.Add(Loc.T("Presse_Papiers"));
            if (rdp.RedirectDrives) on.Add(Loc.T("Lecteurs_Locaux"));
            if (rdp.RedirectPrinters) on.Add(Loc.T("Imprimantes"));
            if (rdp.RedirectSmartCards) on.Add(Loc.T("Cartes_A_Puce"));
            SummaryRdp.Text = on.Count == 0 ? Loc.T("Folder_RdpNothing") : string.Join(", ", on);
        }

        SummaryRdp.ToolTip = SummaryRdp.Text;
        SummaryFields.ToolTip = SummaryFields.Text;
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

    private readonly List<TypeRow> _types;

    private FolderType SelectedType => (TypeBox?.SelectedItem as TypeRow)?.Type ?? FolderType.Folder;

    private void OnTypeOrNameChanged(object sender, EventArgs e)
    {
        if (TypeHint is null || _fields is null)
        {
            return;
        }

        if (_appearance is not null)
        {
            _appearance.Kind = EntryIcons.Kind(SelectedType);
        }

        UpdateHeaderIcon();
        var prefix = Workspace.Prefix(SelectedType);
        var name = NameBox.Text.Trim();
        TypeHint.Text = Loc.F("Folder_TypeHint", prefix, name);
        foreach (var field in _fields)
        {
            field.Prefix = prefix;
        }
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

        var sshAccount = SshAccountBox.Text.Trim();
        if (sshAccount.Length > 0 && !sshAccount.Contains('$') && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(sshAccount))
        {
            TopWindow.Show(Loc.F("Problem_BadSshAccount", sshAccount), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _folder.Name = name;
        _folder.FolderType = SelectedType;
        _folder.Icon = null;
        _folder.IsFavorite = FavoriteToggle.IsChecked == true;
        _folder.Color = _appearance?.Color ?? string.Empty;
        _folder.PlatformId = (PlatformBox.SelectedItem as PlatformChoice)?.Id;
        _folder.SupportAccount = SupportAccountBox.Text.Trim();
        _folder.SshAccount = SshAccountBox.Text.Trim();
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
            RefreshSummary();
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
