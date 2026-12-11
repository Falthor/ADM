using Adm.App.Infrastructure;
using System.Windows;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>Direct RDP entry (outside CyberArk), with its credentials.</summary>
public partial class RdpDialog : Window
{
    private readonly RdpEditViewModel _editor;

    public RdpDialog(RdpEditViewModel editor)
    {
        InitializeComponent();
        WindowBar.UseAsHeader(this, TitleHeader);
        _editor = editor;
        DataContext = editor;
        Title = string.IsNullOrEmpty(editor.Name) ? Loc.T("Rdp_NewTitle") : Loc.F("Rdp_EditTitle", editor.Name);
        Loaded += (_, _) => NameBox.Focus();
    }

    /// <summary>Click on the header icon: opens the "Apparence" page.</summary>
    private void OnOpenAppearance(object? sender, EventArgs e) => Tabs.SelectedItem = AppearanceTab;

    private void OnShowVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_editor.Workspace, _editor.Entry.ParentId, withFolderContext: true) { Owner = this }.ShowDialog();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var errors = _editor.Validate();
        if (errors.Count > 0)
        {
            TopWindow.Show(string.Join(Environment.NewLine, errors), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _editor.Apply();
        DialogResult = true;
    }

    /// <summary>Copies the entry's ID (to search it in the Journal tab or give it to the support).</summary>
    private void OnCopyId(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(_editor.Entry.Id.ToString("D"));
            CopyIdGlyph.Text = "\uE73E";
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Clipboard busy: click again.
        }
    }
}
