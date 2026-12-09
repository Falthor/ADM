using System.Windows;
using System.Windows.Controls;

namespace Adm.App.Views;

/// <summary>"Connexion emergency" / "Mot de passe emergency": the reason asked first.</summary>
public partial class EmergencyReasonDialog : Window
{
    public EmergencyReasonDialog(string title, string subtitle, string action, string glyph, string initial)
    {
        InitializeComponent();
        Title = title;
        HeaderText.Text = title;
        SubText.Text = subtitle;
        HeaderGlyph.Text = glyph;
        OkButton.Content = action;
        ReasonBox.Text = initial;
        Loaded += (_, _) =>
        {
            ReasonBox.Focus();
            ReasonBox.SelectAll();
        };
    }

    public string Reason { get; private set; } = string.Empty;

    private void OnReasonChanged(object sender, TextChangedEventArgs e) => OkButton.IsEnabled = ReasonBox.Text.Trim().Length > 0;

    private void OnOk(object sender, RoutedEventArgs e)
    {
        Reason = ReasonBox.Text.Trim();
        if (Reason.Length > 0)
        {
            DialogResult = true;
        }
    }
}
