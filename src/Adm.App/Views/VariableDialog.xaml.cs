using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>Name and value of one user variable, like RDM's "New variable" box.</summary>
public partial class VariableDialog : Window
{
    private readonly HashSet<string> _otherNames;

    public VariableDialog(UserVariable variable, IEnumerable<string> otherNames)
    {
        InitializeComponent();
        Variable = variable;
        _otherNames = new HashSet<string>(otherNames, StringComparer.OrdinalIgnoreCase);
        Title = string.IsNullOrEmpty(variable.Name) ? "Nouvelle variable" : "Modifier la variable";
        NameBox.Text = variable.Name;
        ValueBox.Text = variable.Value;
        Loaded += (_, _) => NameBox.Focus();
    }

    public UserVariable Variable { get; }

    private string CleanName => NameBox.Text.Trim().Trim('$');

    private void OnNameChanged(object sender, TextChangedEventArgs e) =>
        TokenText.Text = CleanName.Length == 0 ? "S'utilise sous la forme $NOM$." : $"S'utilise sous la forme ${CleanName}$.";

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = CleanName;
        string? error = null;
        if (!Regex.IsMatch(name, "^[A-Za-z0-9_]+$"))
        {
            error = "Le nom ne peut contenir que des lettres, des chiffres et _.";
        }
        else if (Workspace.IsBuiltInName(name))
        {
            error = $"${name}$ est calculée automatiquement par ADM ($USER$, $PARENT_NAME$, $DOMAIN_NAME$, $CUSTOM_FIELD1$…) : choisis un autre nom.";
        }
        else if (_otherNames.Contains(name))
        {
            error = $"La variable ${name}$ existe déjà.";
        }

        if (error is not null)
        {
            MessageBox.Show(this, error, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Variable.Name = name;
        Variable.Value = ValueBox.Text;
        DialogResult = true;
    }
}
