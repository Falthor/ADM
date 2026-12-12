using Adm.App.Infrastructure;
using System.Windows;
using Adm.App.ViewModels;
using Adm.Core.Localization;

namespace Adm.App.Views;

public partial class ConnectionDialog : Window
{
    private readonly ConnectionEditViewModel _editor;

    public ConnectionDialog(ConnectionEditViewModel editor)
    {
        InitializeComponent();
        WindowBar.UseAsHeader(this, TitleHeader);
        _editor = editor;
        DataContext = editor;
        var kind = editor.IsVSphere ? "VSphere" : editor.IsSsh ? "Linux" : "Connection";
        Title = string.IsNullOrEmpty(editor.Name) ? Loc.T($"{kind}_NewTitle") : Loc.F($"{kind}_EditTitle", editor.Name);
        Loaded += (_, _) => NameBox.Focus();
        // PVWA session opened or closed elsewhere (top bar): the loupe of "Support account" follows.
        EventHandler refresh = (_, _) => editor.RefreshSupportSearch();
        SupportAccountSearch.StateChanged += refresh;
        Closed += (_, _) => SupportAccountSearch.StateChanged -= refresh;
    }

    /// <summary>"Modifier…" under the command: opens the RDP settings page (after the "Avancé" title).</summary>
    private void OnEditRdp(object sender, RoutedEventArgs e) => Tabs.SelectedItem = RdpTab;

    /// <summary>Click on the header icon: opens the "Apparence" page.</summary>
    private void OnOpenAppearance(object? sender, EventArgs e) => Tabs.SelectedItem = AppearanceTab;

    private void OnShowVariables(object sender, RoutedEventArgs e) =>
        new VariablesBrowserDialog(_editor.Workspace, _editor.FolderId, withFolderContext: true) { Owner = this }.ShowDialog();

    private void OnOk(object sender, RoutedEventArgs e)
    {
        var errors = _editor.Validate();
        if (errors.Count > 0)
        {
            TopWindow.Show(string.Join(Environment.NewLine, errors), "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!_editor.PreviewIsValid
            && TopWindow.Show(_editor.Preview + Environment.NewLine + Environment.NewLine + Loc.T("Connection_SaveAnyway"), "ADM",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            return;
        }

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
