using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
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
    private RdpOptions? _rdpOptions;

    public FolderDialog(FolderEntry folder, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass)
    {
        InitializeComponent();
        _folder = folder;
        _workspace = workspace;
        _rdpOptions = folder.DefaultRdpOptions;
        _rdp = new RdpSettingsViewModel(folder.DefaultRdpOptions, () => ChoiceLists.InheritedRdp(_workspace, SelectedParentId), o => _rdpOptions = o);
        Title = string.IsNullOrEmpty(folder.Name) ? Loc.T("Nouveau_Dossier") : Loc.F("Folder_EditTitle", folder.Name);

        _fields = folder.CustomFields.Select((f, i) => new FieldRow(i + 1, f.Title, f.Value)).ToList();
        FieldList.ItemsSource = _fields;

        NameBox.Text = folder.Name;
        _types = FolderTypeChoice.All.Select(c => new TypeRow(c.Type, c.Label)).ToList();
        TypeBox.ItemsSource = _types;
        TypeBox.SelectedItem = _types.First(c => c.Type == folder.FolderType);
        var parents = ChoiceLists.Folders(workspace, exclude: folder);
        ParentBox.ItemsSource = parents;
        ParentBox.SelectedItem = parents.FirstOrDefault(c => c.Id == folder.ParentId) ?? parents[0];
        ColorBox.Kind = EntryIcons.Kind(folder.FolderType);
        ColorBox.SelectedColor = folder.Color;
        UpdateHeaderIcon();
        var platforms = ChoiceLists.ForFolder(workspace);
        PlatformBox.ItemsSource = platforms;
        PlatformBox.SelectedItem = platforms.FirstOrDefault(c => c.Id == folder.PlatformId) ?? platforms[0];
        DescriptionBox.Text = folder.Description;
        RdpPanel.DataContext = _rdp;
        _credentials = new CredentialsViewModel(folder.Credentials, isFolder: true, () => _workspace.InheritedCredentials(SelectedParentId), personal, keePass);
        CredentialsPanel.DataContext = _credentials;

        Loaded += (_, _) => NameBox.Focus();
    }

    private readonly CredentialsViewModel _credentials;

    private Guid? SelectedParentId => (ParentBox?.SelectedItem as FolderChoice)?.Id;

    private void OnParentChanged(object sender, SelectionChangedEventArgs e)
    {
        _rdp?.Refresh();
        _credentials?.RefreshInherited();
    }

    private readonly List<TypeRow> _types;

    private FolderType SelectedType => (TypeBox?.SelectedItem as TypeRow)?.Type ?? FolderType.Folder;

    private void OnTypeOrNameChanged(object sender, EventArgs e)
    {
        if (TypeHint is null || _fields is null)
        {
            return;
        }

        ColorBox.Kind = EntryIcons.Kind(SelectedType);
        UpdateHeaderIcon();
        var prefix = Workspace.Prefix(SelectedType);
        var name = NameBox.Text.Trim();
        TypeHint.Text = Loc.F("Folder_TypeHint", prefix, name);
        foreach (var field in _fields)
        {
            field.Prefix = prefix;
        }
    }

    private void OnColorChanged(object sender, SelectionChangedEventArgs e) => UpdateHeaderIcon();

    /// <summary>The header icon follows the folder type and the color as they change.</summary>
    private void UpdateHeaderIcon()
    {
        if (HeaderIcon is null || ColorBox is null || _types is null)
        {
            return;
        }

        var kind = EntryIcons.Kind(SelectedType);
        var color = ColorBox.SelectedColor is { Length: > 0 } chosen ? chosen : EntryIcons.DefaultColor(kind);
        HeaderIcon.Kind = kind;
        HeaderIcon.Color = ThemeManager.Brush(ThemeManager.Adapt(color));
        // The type list shows each type's icon in the chosen color.
        foreach (var row in _types)
        {
            row.Color = ThemeManager.Adapt(ColorBox.SelectedColor is { Length: > 0 } c ? c : EntryIcons.DefaultColor(row.Kind));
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
            MessageBox.Show(this, Loc.T("Folder_NameRequired"), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_credentials.Validate() is { } credentialsError)
        {
            MessageBox.Show(this, credentialsError, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _folder.Name = name;
        _folder.FolderType = SelectedType;
        _folder.Icon = null;
        _folder.ParentId = (ParentBox.SelectedItem as FolderChoice)?.Id;
        _folder.Color = ColorBox.SelectedColor ?? string.Empty;
        _folder.PlatformId = (PlatformBox.SelectedItem as PlatformChoice)?.Id;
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

    private sealed class FieldRow : INotifyPropertyChanged
    {
        private string _prefix = "FOLDER";

        public FieldRow(int number, string title, string value)
        {
            Number = number;
            Title = title;
            Value = value;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Number { get; }

        public string TitleLabel => Loc.F("Folder_FieldTitle", Number);

        public string Title { get; set; }

        public string Value { get; set; }

        public string Prefix
        {
            set
            {
                _prefix = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Usage)));
            }
        }

        public string Usage => Loc.F("Folder_FieldUsage", Number, _prefix);
    }
}
