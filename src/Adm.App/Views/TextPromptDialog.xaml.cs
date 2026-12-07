using System.Windows;

namespace Adm.App.Views;

public partial class TextPromptDialog : Window
{
    public TextPromptDialog(string title, string label, string initial)
    {
        InitializeComponent();
        Title = title;
        Label.Text = label;
        Input.Text = initial;
        Loaded += (_, _) => { Input.Focus(); Input.SelectAll(); };
    }

    public string Value => Input.Text;

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
