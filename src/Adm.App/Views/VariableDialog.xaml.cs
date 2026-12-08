using Adm.App.Infrastructure;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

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
        Title = string.IsNullOrEmpty(variable.Name) ? Loc.T("Variable_NewTitle") : Loc.T("Variable_EditTitle");
        NameBox.Text = variable.Name;
        ValueBox.Text = variable.Value;
        Loaded += (_, _) => NameBox.Focus();
    }

    public UserVariable Variable { get; }

    private string CleanName => NameBox.Text.Trim().Trim('$');

    private void OnNameChanged(object sender, TextChangedEventArgs e) =>
        TokenText.Text = Loc.F("Variable_Usage", CleanName.Length == 0 ? Loc.T("Variable_NamePlaceholder") : CleanName);

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var name = CleanName;
        string? error = null;
        if (!Regex.IsMatch(name, "^[A-Za-z0-9_]+$"))
        {
            error = Loc.T("Variable_InvalidName");
        }
        else if (Workspace.IsBuiltInName(name))
        {
            error = Loc.F("Variable_BuiltIn", name);
        }
        else if (_otherNames.Contains(name))
        {
            error = Loc.F("Variable_Exists", name);
        }

        if (error is not null)
        {
            TopWindow.Show(error, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Variable.Name = name;
        Variable.Value = ValueBox.Text;
        DialogResult = true;
    }
}
