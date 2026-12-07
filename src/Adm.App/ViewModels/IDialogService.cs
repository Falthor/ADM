using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Dialogs edit copies: a null result means Cancel.</summary>
public interface IDialogService
{
    FolderEntry? EditFolder(FolderEntry folder, Workspace workspace);

    ConnectionEntry? EditConnection(ConnectionEntry entry, Workspace workspace, string? templateName = null);

    /// <summary>"From scratch or from a template" then the matching form. Returns the new entry.</summary>
    ConnectionEntry? CreateConnection(Workspace workspace, Guid? folderId);

    /// <summary>Template manager. Returns true when the user's templates changed.</summary>
    bool ManageTemplates(Workspace workspace);

    UserSettings? EditSettings(UserSettings settings, Workspace workspace, Func<UserSettings, Task<BridgeEntry?>> pickKeePassEntry);

    string? AskText(string title, string label, string initial);

    bool Confirm(string message);

    void ShowError(string message);
}
