using System.IO;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Storage;
using Microsoft.Win32;

namespace Adm.App.Views;

/// <summary>Template manager. Edits copies of the user's templates; Save replaces them.</summary>
public partial class TemplatesDialog : Window
{
    private readonly Workspace _workspace;
    private readonly ObservableCollection<TemplateEditViewModel> _items = new();

    public TemplatesDialog(Workspace workspace)
    {
        InitializeComponent();
        _workspace = workspace;
        foreach (var template in workspace.AllTemplates)
        {
            _items.Add(new TemplateEditViewModel(EntryCloner.Clone(template), workspace));
        }

        var view = CollectionViewSource.GetDefaultView(_items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(TemplateEditViewModel.Origin)));
        view.SortDescriptions.Add(new SortDescription(nameof(TemplateEditViewModel.IsTeam), ListSortDirection.Ascending));
        view.SortDescriptions.Add(new SortDescription(nameof(TemplateEditViewModel.Name), ListSortDirection.Ascending));
        TemplateList.ItemsSource = view;
        if (_items.Count > 0)
        {
            TemplateList.SelectedIndex = 0;
        }

        RefreshEditor();
    }

    private TemplateEditViewModel? Selected => TemplateList.SelectedItem as TemplateEditViewModel;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshEditor();

    private void RefreshEditor()
    {
        Editor.DataContext = Selected;
        Editor.Visibility = Selected is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = Selected is null ? Visibility.Visible : Visibility.Collapsed;
        DeleteButton.IsEnabled = Selected?.IsEditable == true;
    }

    private void Add(EntryTemplate template)
    {
        var item = new TemplateEditViewModel(template, _workspace);
        _items.Add(item);
        TemplateList.SelectedItem = item;
        TemplateList.ScrollIntoView(item);
    }

    private void OnNew(object sender, RoutedEventArgs e) =>
        Add(new EntryTemplate { Name = "Nouveau modèle", AddressPattern = EntryTemplate.ServerPlaceholder });

    private void OnDuplicate(object sender, RoutedEventArgs e)
    {
        if (Selected is null)
        {
            return;
        }

        var copy = EntryCloner.Clone(Selected.Template);
        copy.Id = Guid.NewGuid();
        copy.IsTeam = false;
        copy.Name += " (copie)";
        Add(copy);
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (Selected is { IsEditable: true } item
            && MessageBox.Show(this, $"Supprimer le modèle « {item.Name} » ? Les entrées déjà créées ne changent pas.", "ADM",
                MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _items.Remove(item);
        }
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (Selected is null)
        {
            return;
        }

        var dialog = new SaveFileDialog { Filter = "Modèle ADM (*.admtemplate.json)|*.admtemplate.json", FileName = Selected.Name + ".admtemplate.json" };
        if (dialog.ShowDialog(this) == true)
        {
            TemplateFile.Write(dialog.FileName, Selected.Template);
        }
    }

    private void OnImport(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Modèle ADM (*.admtemplate.json)|*.admtemplate.json|JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var template = TemplateFile.Read(dialog.FileName);

            // A folder id from someone else's tree means nothing here.
            if (template.ParentId is { } parent && _workspace.Find(parent) is not FolderEntry)
            {
                template.ParentId = null;
            }

            Add(template);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            MessageBox.Show(this, $"Impossible de lire ce modèle : {ex.Message}", "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var mine = _items.Where(i => i.IsEditable).ToList();
        if (mine.Any(i => string.IsNullOrWhiteSpace(i.Name)))
        {
            MessageBox.Show(this, "Chaque modèle doit avoir un nom.", "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _workspace.Data.Templates.Clear();
        _workspace.Data.Templates.AddRange(mine.Select(i => i.Template));
        DialogResult = true;
    }
}
