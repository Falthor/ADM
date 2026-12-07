using System.Windows;
using System.Windows.Controls;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.Models;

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

        Banner.Text = $"Modèle « {template.Name} ». Remplis le nom et le serveur ; tout le reste vient du modèle et reste modifiable ensuite.";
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
            ? $"hérite du dossier ({resolved.Platform?.Name ?? "aucune"})"
            : resolved.Platform?.Name ?? _template.PlatformId;
        Summary.Text = $"{entry.ConnectionComponent} · Plateforme : {platform}"
            + (_template.Account is null ? string.Empty : $" · Compte : {_template.Account}")
            + $"{Environment.NewLine}RDP{(entry.Options is null ? " (hérité)" : string.Empty)} : plein écran {YesNo(resolved.Options.StartFullScreen)} · presse-papiers {YesNo(resolved.Options.RedirectClipboard)}"
            + $" · lecteurs {YesNo(resolved.Options.RedirectDrives)} · imprimantes {YesNo(resolved.Options.RedirectPrinters)}";
    }

    private static string YesNo(bool value) => value ? "oui" : "non";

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
            errors.Add("Le nom est obligatoire.");
        }

        if (string.IsNullOrWhiteSpace(ServerBox.Text))
        {
            errors.Add("Le serveur est obligatoire.");
        }

        if (string.IsNullOrWhiteSpace(entry.Account))
        {
            errors.Add("Choisis le compte de support.");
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
