using System.Windows;
using System.Windows.Controls;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>First step of "Nouvelle entrée": from scratch or from a template (like RDM).</summary>
public partial class NewEntryDialog : Window
{
    private readonly Workspace _workspace;
    private readonly Func<bool> _manageTemplates;

    public NewEntryDialog(Workspace workspace, Func<bool> manageTemplates)
    {
        InitializeComponent();
        _workspace = workspace;
        _manageTemplates = manageTemplates;
        Fill();
        if (TemplateList.Items.Count == 0)
        {
            ScratchOption.IsChecked = true;
        }
    }

    /// <summary>Null when the user starts from scratch.</summary>
    public EntryTemplate? SelectedTemplate { get; private set; }

    private void Fill()
    {
        var filter = SearchBox.Text.Trim();
        TemplateList.ItemsSource = _workspace.AllTemplates
            .Where(t => filter.Length == 0 || t.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(t => t.IsTeam)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new Row(
                t,
                t.Name,
                t.PlatformId is null ? "Hérite du dossier" : _workspace.FindPlatform(t.PlatformId)?.Name ?? t.PlatformId,
                t.Account ?? "au choix",
                t.IsTeam ? "Équipe" : "Moi"))
            .ToList();
        if (TemplateList.Items.Count > 0)
        {
            TemplateList.SelectedIndex = 0;
        }
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Fill();

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (TemplateList is null)
        {
            return;
        }

        var templates = TemplateOption.IsChecked == true;
        TemplateList.IsEnabled = templates;
        SearchPanel.IsEnabled = templates;
    }

    private void OnManageTemplates(object sender, RoutedEventArgs e)
    {
        _manageTemplates();
        Fill();
    }

    private void OnTemplateDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => OnContinue(sender, e);

    private void OnContinue(object sender, RoutedEventArgs e)
    {
        if (TemplateOption.IsChecked == true)
        {
            if (TemplateList.SelectedItem is not Row row)
            {
                MessageBox.Show(this, "Choisis un modèle, ou « Partir de zéro ».", "ADM", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            SelectedTemplate = row.Template;
        }

        DialogResult = true;
    }

    private sealed record Row(EntryTemplate Template, string Name, string Platform, string Account, string Origin);
}
