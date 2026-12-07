using System.Windows;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.App.Views;

public sealed class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner)
    {
        _owner = owner;
    }

    private Window Owner => _owner.OwnedWindows.OfType<Window>().LastOrDefault(w => w.IsActive) ?? _owner;

    public FolderEntry? EditFolder(FolderEntry folder, Workspace workspace) =>
        new FolderDialog(folder, workspace) { Owner = Owner }.ShowDialog() == true ? folder : null;

    public ConnectionEntry? EditConnection(ConnectionEntry entry, Workspace workspace, string? templateName = null) =>
        new ConnectionDialog(new ConnectionEditViewModel(entry, workspace, templateName)) { Owner = Owner }.ShowDialog() == true ? entry : null;

    public ConnectionEntry? CreateConnection(Workspace workspace, Guid? folderId)
    {
        var chooser = new NewEntryDialog(workspace, () => ManageTemplates(workspace, ownerOverride: null)) { Owner = Owner };
        if (chooser.ShowDialog() != true)
        {
            return null;
        }

        if (chooser.SelectedTemplate is not { } template)
        {
            return EditConnection(new ConnectionEntry { ParentId = folderId }, workspace);
        }

        var quick = new TemplateEntryDialog(template, workspace, folderId) { Owner = Owner };
        if (quick.ShowDialog() != true || quick.Result is null)
        {
            return null;
        }

        return quick.OpenFullForm ? EditConnection(quick.Result, workspace, template.Name) : quick.Result;
    }

    public bool ManageTemplates(Workspace workspace) => ManageTemplates(workspace, ownerOverride: null);

    private bool ManageTemplates(Workspace workspace, Window? ownerOverride) =>
        new TemplatesDialog(workspace) { Owner = ownerOverride ?? Owner }.ShowDialog() == true;

    public UserSettings? EditSettings(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<UserSettings, Task<BridgeEntry?>> pickKeePassEntry) =>
        new SettingsDialog(settings, variables, workspace, pickKeePassEntry) { Owner = Owner }.ShowDialog() == true ? settings : null;

    public string? AskText(string title, string label, string initial)
    {
        var dialog = new TextPromptDialog(title, label, initial) { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    public bool Confirm(string message) =>
        MessageBox.Show(Owner, message, "ADM", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowError(string message) =>
        MessageBox.Show(Owner, message, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);
}
