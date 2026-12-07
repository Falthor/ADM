using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Adm.Core;

namespace Adm.App.Views;

/// <summary>Every variable an entry can use, by category, like RDM's variable list. Copies the chosen one.</summary>
public partial class VariablesBrowserDialog : Window
{
    private readonly IReadOnlyList<VariableInfo> _all;

    /// <param name="parentId">Folder the values are seen from; ignored when <paramref name="withFolderContext"/> is false.</param>
    public VariablesBrowserDialog(Workspace workspace, Guid? parentId, bool withFolderContext)
    {
        InitializeComponent();
        _all = workspace.Catalog(parentId, withFolderContext);
        ContextText.Text = withFolderContext
            ? $"Valeurs vues depuis : {(parentId is null ? "(racine)" : workspace.FolderPath(parentId))}. Double-clic ou « Copier » pour copier la variable, puis colle-la dans un champ."
            : "Toutes les variables disponibles. Les valeurs des variables de dossier dépendent du dossier de chaque entrée.";
        if (!withFolderContext)
        {
            ValueColumn.Header = "Valeur";
        }

        Fill();
        Loaded += (_, _) => SearchBox.Focus();
    }

    /// <summary>Token copied last, e.g. "$DOMAIN_NAME$".</summary>
    public string? CopiedToken { get; private set; }

    private void Fill()
    {
        var filter = SearchBox.Text.Trim();
        var items = _all
            .Where(v => filter.Length == 0
                || v.Name.Contains(filter.Trim('$'), StringComparison.OrdinalIgnoreCase)
                || v.Description.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                || v.Category.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
        var view = new ListCollectionView(items);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(VariableInfo.Category)));
        VariableGrid.ItemsSource = view;
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Fill();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        if (VariableGrid.SelectedItem is not VariableInfo variable)
        {
            return;
        }

        try
        {
            Clipboard.SetText(variable.Token);
            CopiedToken = variable.Token;
            StatusText.Text = $"{variable.Token} copiée.";
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            StatusText.Text = "Presse-papiers occupé, réessaie.";
        }
    }
}
