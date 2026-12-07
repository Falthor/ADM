using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Views;

public partial class FolderDialog : Window
{
    private readonly FolderEntry _folder;
    private readonly ObservableCollection<VariableRow> _variables;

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

        _variables = new ObservableCollection<VariableRow>(folder.Variables.Select(v => new VariableRow { Name = v.Key, Value = v.Value }));
        VariablesGrid.ItemsSource = _variables;
        Loaded += (_, _) => NameBox.Focus();
    }

    private void OnAddVariable(object sender, RoutedEventArgs e)
    {
        var row = new VariableRow { Name = "NOUVELLE_VARIABLE" };
        _variables.Add(row);
        VariablesGrid.SelectedItem = row;
        VariablesGrid.ScrollIntoView(row);
    }

    private void OnRemoveVariable(object sender, RoutedEventArgs e)
    {
        if (VariablesGrid.SelectedItem is VariableRow row)
        {
            _variables.Remove(row);
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        VariablesGrid.CommitEdit();
        var name = NameBox.Text.Trim();
        var errors = new List<string>();
        if (name.Length == 0)
        {
            errors.Add("Le nom du dossier est obligatoire.");
        }

        var rows = _variables.Select(v => (Name: v.Name.Trim().Trim('$'), Value: v.Value ?? string.Empty)).ToList();
        foreach (var bad in rows.Where(r => !Regex.IsMatch(r.Name, "^[A-Za-z0-9_]+$")))
        {
            errors.Add($"Nom de variable invalide « {bad.Name} » : lettres, chiffres et _ uniquement.");
        }

        foreach (var dup in rows.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            errors.Add($"La variable {dup.Key} est définie deux fois.");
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
        _folder.Variables = rows.ToDictionary(r => r.Name, r => r.Value);
        DialogResult = true;
    }

    public sealed class VariableRow
    {
        public string Name { get; set; } = string.Empty;

        public string Value { get; set; } = string.Empty;
    }
}
