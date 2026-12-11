using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Dialogs edit copies: a null result means Cancel.</summary>
public interface IDialogService
{
    FolderEntry? EditFolder(FolderEntry folder, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass);

    ConnectionEntry? EditConnection(ConnectionEntry entry, Workspace workspace, IKeePassAccess keePass);

    RdpEntry? EditRdp(RdpEntry entry, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass);

    /// <summary>"Nouvelle entrée": entry type (session or folder) or a template.</summary>
    NewEntryChoice? ChooseNewEntry(Workspace workspace, IReadOnlyList<string> recentTypes, string? category = null);

    /// <summary>"Déplacer…": destination folder of <paramref name="entry"/>; null = Cancel.</summary>
    MoveTarget? ChooseFolder(Workspace workspace, IReadOnlyList<Entry> entries);

    /// <summary>Login and password of an RDP entry, password hidden until the eye is pressed.</summary>
    void ShowPassword(string entryName, string userName, string password);

    /// <summary>"Mot de passe PSM" for a platform set to manual entry; null = Cancel.</summary>
    PsmPasswordAnswer? AskPsmPassword(string platformName, string target, string psmHost, string userName);

    /// <summary>Yes = true, No = false, Cancel = null.</summary>
    bool? AskYesNoCancel(string message);

    /// <summary>A CyberArk PSM connection from scratch or, with a template, the quick form.</summary>
    ConnectionEntry? CreateConnection(Workspace workspace, IKeePassAccess keePass, Guid? folderId, EntryTemplate? template);

    /// <summary>Template manager. Returns true when the user's templates changed.</summary>
    bool ManageTemplates(Workspace workspace);

    /// <summary>Edits the settings and, in place on OK, the copy of the user's variables.</summary>
    /// <summary>The last settings window was closed by "Voir le journal" (Paramètres › Journal).</summary>
    bool SettingsAskedJournal { get; }

    UserSettings? EditSettings(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<KeePassDatabase, Task<KeePassTree?>> listKeePass, IKeeperSession keeper, string? page = null);

    /// <summary>"Connexion à Keeper": SSO page, device approval, vault opened. False = cancelled or failed.</summary>
    bool SignInKeeper(Adm.Core.Keeper.KeeperClient client, string email);

    /// <summary>"Choisir le compte" of Identifiants in mode Sélection (last used first); null = Cancel.</summary>
    KeePassEntryRef? ChooseKeePassAccount(KeePassCredential credential, string databaseName, string forName);

    /// <summary>"Choisis l'entrée KeePass" (tree, search); null = Cancel. <paramref name="keeper"/>: records of the Keeper vault.</summary>
    KeePassEntryRef? PickKeePassEntry(KeePassTree tree, string forName, string kdbxPath, Func<Task<KeePassTree?>> reload, string? selectedUuid, bool keeper = false);

    /// <summary>"Connexion au PVWA" (PingID then PVWA in the built-in browser): API token, null = Cancel.</summary>
    /// <param name="startUrl">IdP-initiated sign-in page from the IT config; empty = the PVWA SAML page.</param>
    Adm.Core.Pvwa.PvwaSignIn? SignInPvwa(string pvwaUrl, string startUrl, bool samlApiLogon);

    /// <summary>Reason (INC number) before an emergency connection or password; null = Cancel.</summary>
    string? AskEmergencyReason(bool connect, string subtitle, string initial);

    /// <summary>Asks the .kdbx file when none is set; null = cancelled.</summary>
    string? AskKdbxPath();

    /// <summary>"Choisir le compte de support" (PVWA (SSO)); null when cancelled.</summary>
    (Adm.Core.Pvwa.PvwaSupportAccount Account, bool Remember)? PickPvwaAccount(string entryName, string info, string search, IReadOnlyList<Adm.Core.Pvwa.PvwaSupportAccount> accounts);

    /// <summary>"Mot de passe emergency": shown, copied on demand, never saved.</summary>
    void ShowEmergencyPassword(string userName, string address, string password, string reason);

    /// <summary>"Connexion rapide à un serveur" (Windows or Linux, server typed): entry to open and whether to save it; null = Cancel.</summary>
    (ConnectionEntry Entry, bool Save)? QuickServer(Workspace workspace, Guid? folderId, string server, bool linux);

    string? AskText(string title, string label, string initial);

    bool Confirm(string message);

    void ShowError(string message);

    void ShowInfo(string message);

    /// <summary>"Ouvrir" window; null = Cancel.</summary>
    string[]? OpenFiles(string filter, bool multiple);

    /// <summary>"Enregistrer sous" window; null = Cancel.</summary>
    string? SaveFile(string filter, string defaultName);
}

/// <summary>Folder chosen in "Déplacer…"; null = root.</summary>
public sealed record MoveTarget(Guid? FolderId);

/// <summary>What the user chose in "Nouvelle entrée".</summary>
public sealed record NewEntryChoice(string Key, FolderType? FolderType = null, EntryTemplate? Template = null)
{
    public const string Rdp = "rdp";
    /// <summary>CyberArk Windows (PSM-RDP); key kept from the "CyberArk PSM" type for "Récents".</summary>
    public const string Psm = "psm";
    public const string Linux = "linux";
    public const string VSphere = "vsphere";
    public const string Emergency = "emergency";
    public const string FolderPrefix = "folder:";
}

/// <summary>Answer of the PSM password window. <see cref="Keep"/>: keep it in memory until ADM closes.</summary>
public sealed record PsmPasswordAnswer(Adm.Core.KeePass.PsmCredential Credential, bool Keep);
