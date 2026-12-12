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
        LinuxValueBox.Text = variable.Value;
        (variable.System == VariableSystem.Linux ? LinuxChoice : WindowsChoice).IsChecked = true;
        Loaded += (_, _) => NameBox.Focus();
    }

    public UserVariable Variable { get; }

    private string CleanName => NameBox.Text.Trim().Trim('$');

    private bool IsLinux => LinuxChoice.IsChecked == true;

    private void OnSystemChanged(object sender, RoutedEventArgs e)
    {
        if (ValueBox is null || LinuxValueBox is null)
        {
            return;
        }

        // The value follows the switch, so nothing typed is lost.
        if (IsLinux)
        {
            LinuxValueBox.Text = ValueBox.Text.Trim();
        }
        else
        {
            ValueBox.Text = LinuxValueBox.Text;
        }

        ValueBox.Visibility = IsLinux ? Visibility.Collapsed : Visibility.Visible;
        LinuxValueBox.Visibility = IsLinux ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnNameChanged(object sender, TextChangedEventArgs e)
    {
        // Shown only once a name is typed: an empty line would add a gap the other fields do not have.
        TokenText.Text = Loc.F("Variable_Usage", CleanName.Length == 0 ? Loc.T("Variable_NamePlaceholder") : CleanName);
        TokenText.Visibility = CleanName.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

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

        var value = IsLinux ? LinuxValueBox.Text.Trim() : ValueBox.Text;
        if (error is null && IsLinux && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(value))
        {
            error = Loc.F("Problem_BadSshAccount", value);
        }

        if (error is not null)
        {
            TopWindow.Show(error, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Variable.Name = name;
        Variable.Value = value;
        Variable.System = IsLinux ? VariableSystem.Linux : VariableSystem.Windows;
        DialogResult = true;
    }
}
