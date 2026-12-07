using System.Windows;
using Adm.App.ViewModels;

namespace Adm.App.Views;

public partial class ConnectionDialog : Window
{
    private readonly ConnectionEditViewModel _editor;

    public ConnectionDialog(ConnectionEditViewModel editor)
    {
        InitializeComponent();
        _editor = editor;
        DataContext = editor;
        Title = string.IsNullOrEmpty(editor.Name) ? "Nouvelle connexion PSM" : $"Connexion PSM – {editor.Name}";
        Loaded += (_, _) => NameBox.Focus();
    }

    private void OnShowVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_editor.Workspace, _editor.FolderId, withFolderContext: true) { Owner = this }.ShowDialog();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var errors = _editor.Validate();
        if (errors.Count > 0)
        {
            MessageBox.Show(this, string.Join(Environment.NewLine, errors), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!_editor.PreviewIsValid
            && MessageBox.Show(this, $"{_editor.Preview}{Environment.NewLine}{Environment.NewLine}Enregistrer quand même ?", "ADM",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

        DialogResult = true;
    }
}
