using System.Windows;
using System.Windows.Controls;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>Second step from a template: only the name, the server and, if the template asks, the account.</summary>
public partial class TemplateEntryDialog : Window
{
    private readonly EntryTemplate _template;
    private readonly Workspace _workspace;
    private bool _nameTouched;

    public TemplateEntryDialog(EntryTemplate template, Workspace workspace, Guid? folderId)
    {
        InitializeComponent();
        _template = template;
        _workspace = workspace;

        Banner.Text = Loc.F("TemplateEntry_Banner", template.Name);
        var folders = ChoiceLists.Folders(workspace);
        FolderBox.ItemsSource = folders;
        FolderBox.SelectedItem = folders.FirstOrDefault(f => f.Id == (template.ParentId ?? folderId)) ?? folders[0];
        AccountPanel.Visibility = template.Account is null ? Visibility.Visible : Visibility.Collapsed;
        RefreshFolderDependent();
        Loaded += (_, _) => NameBox.Focus();
    }

    /// <summary>The created entry; <see cref="OpenFullForm"/> asks the caller to show the full form next.</summary>
    public ConnectionEntry? Result { get; private set; }

    public bool OpenFullForm { get; private set; }

    private Guid? FolderId => (FolderBox.SelectedItem as FolderChoice)?.Id;

    private void OnNameChanged(object sender, TextChangedEventArgs e) => _nameTouched = NameBox.IsKeyboardFocused || _nameTouched;

    private void OnServerChanged(object sender, TextChangedEventArgs e)
    {
        // Name follows the server until the user types a name of their own.
        if (!_nameTouched)
        {
            NameBox.Text = ServerBox.Text.ToUpperInvariant();
        }

        RefreshPreview();
    }

    private void OnFolderChanged(object sender, SelectionChangedEventArgs e) => RefreshFolderDependent();

    private void RefreshFolderDependent()
    {
        if (AccountBox is null)
        {
            return;
        }

        if (AccountBox.ItemsSource is null)
        {
            AccountBox.ItemsSource = _workspace.Variables
                .Where(v => v.Name != "USER")
                .Select(v => new AccountChoice(v.Token, v.Value))
                .ToList();
        }

        RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (Summary is null)
        {
            return;
        }

        var entry = Build();
        var resolved = _workspace.Resolve(entry);
        AddressHint.Text = $"FQDN : {resolved.TargetAddress}";
        var platform = _template.PlatformId is null
            ? Loc.F("TemplateEntry_InheritedPlatform", resolved.Platform?.Name ?? Loc.T("Common_None"))
            : resolved.Platform?.Name ?? _template.PlatformId;
        Summary.Text = Loc.F("TemplateEntry_Summary", entry.ConnectionComponent, platform)
            + (_template.Account is null ? string.Empty : Loc.F("TemplateEntry_SummaryAccount", _template.Account))
            + Environment.NewLine
            + Loc.F(entry.Options is null ? "TemplateEntry_SummaryRdpInherited" : "TemplateEntry_SummaryRdp",
                YesNo(resolved.Options.StartFullScreen), YesNo(resolved.Options.RedirectClipboard),
                YesNo(resolved.Options.RedirectDrives), YesNo(resolved.Options.RedirectPrinters));
    }

    private static string YesNo(bool value) => Loc.T(value ? "Common_Yes" : "Common_No");

    private ConnectionEntry Build() =>
        _template.CreateEntry(NameBox.Text.Trim(), ServerBox.Text.Trim(), AccountBox.Text.Trim(), FolderId);

    private void OnAllFields(object sender, RoutedEventArgs e)
    {
        Result = Build();
        OpenFullForm = true;
        DialogResult = true;
    }

    private void OnCreate(object sender, RoutedEventArgs e)
    {
        var entry = Build();
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(entry.Name))
        {
            errors.Add(Loc.T("Error_NameRequired"));
        }

        if (string.IsNullOrWhiteSpace(ServerBox.Text))
        {
            errors.Add(Loc.T("Error_ServerRequired"));
        }

        if (string.IsNullOrWhiteSpace(entry.Account))
        {
            errors.Add(Loc.T("Error_PickAccount"));
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Result = entry;
        DialogResult = true;
    }
}
