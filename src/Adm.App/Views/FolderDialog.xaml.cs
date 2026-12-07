using System.Windows;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class FolderDialog : Window
{
    private readonly FolderEntry _folder;

    public FolderDialog(FolderEntry folder, Workspace workspace)
    {
        InitializeComponent();
        _folder = folder;
        Title = string.IsNullOrEmpty(folder.Name) ? "Nouveau dossier" : $"Dossier – {folder.Name}";

        NameBox.Text = folder.Name;
        IconBox.ItemsSource = IconGlyphs.Choices;
        IconBox.SelectedValue = EntryIcons.Effective(folder);
        var parents = ChoiceLists.Folders(workspace, exclude: folder);
        ParentBox.ItemsSource = parents;
        ParentBox.SelectedItem = parents.FirstOrDefault(c => c.Id == folder.ParentId) ?? parents[0];
        ColorBox.ItemsSource = IconGlyphs.FolderColors;
        ColorBox.SelectedItem = IconGlyphs.FolderColors.FirstOrDefault(c => string.Equals(c, folder.Color, StringComparison.OrdinalIgnoreCase))
            ?? IconGlyphs.FolderColors[0];
        var platforms = ChoiceLists.ForFolder(workspace);
        PlatformBox.ItemsSource = platforms;
        PlatformBox.SelectedItem = platforms.FirstOrDefault(c => c.Id == folder.PlatformId) ?? platforms[0];

        Loaded += (_, _) => NameBox.Focus();
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = NameBox.Text.Trim();
        var errors = new List<string>();
        if (name.Length == 0)
        {
            errors.Add("Le nom du dossier est obligatoire.");
        }

        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _folder.Name = name;
        _folder.Icon = IconBox.SelectedValue as string == EntryIcons.Folder ? string.Empty : IconBox.SelectedValue as string ?? string.Empty;
        _folder.ParentId = (ParentBox.SelectedItem as FolderChoice)?.Id;
        _folder.Color = ColorBox.SelectedItem as string ?? IconGlyphs.FolderColors[0];
        _folder.PlatformId = (PlatformBox.SelectedItem as PlatformChoice)?.Id;
        DialogResult = true;
    }
}
