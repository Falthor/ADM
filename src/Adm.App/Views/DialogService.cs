using System.Windows;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;

namespace Adm.App.Views;

public sealed class DialogService : IDialogService
{
    private readonly Window _owner;

    public DialogService(Window owner)
    {
        _owner = owner;
    }

    /// <summary>The ADM window on top (a dialog may be open over the main window).</summary>
    private Window Owner => TopWindow.Find() ?? _owner;

    public FolderEntry? EditFolder(FolderEntry folder, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass) =>
        new FolderDialog(folder, workspace, personal, keePass) { Owner = Owner }.ShowDialog() == true ? folder : null;

    public RdpEntry? EditRdp(RdpEntry entry, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass) =>
        new RdpDialog(new RdpEditViewModel(entry, workspace, personal, keePass)) { Owner = Owner }.ShowDialog() == true ? entry : null;

    public NewEntryChoice? ChooseNewEntry(Workspace workspace, IReadOnlyList<string> recentTypes, string? category = null)
    {
        var chooser = new NewEntryDialog(workspace, recentTypes, () => ManageTemplates(workspace, ownerOverride: null), category) { Owner = Owner };
        return chooser.ShowDialog() == true ? chooser.Choice : null;
    }

    public ConnectionEntry? EditConnection(ConnectionEntry entry, Workspace workspace, IKeePassAccess keePass) =>
        new ConnectionDialog(new ConnectionEditViewModel(entry, workspace, keePass)) { Owner = Owner }.ShowDialog() == true ? entry : null;

    /// <summary>New PSM entry: always the full form, filled from the template when one was chosen.</summary>
    public ConnectionEntry? CreateConnection(Workspace workspace, IKeePassAccess keePass, Guid? folderId, EntryTemplate? template)
    {
        if (template is null)
        {
            return EditConnection(new ConnectionEntry { ParentId = folderId }, workspace, keePass);
        }

        var entry = template.CreateEntry(string.Empty, string.Empty, null, folderId);
        // An address pattern such as "<serveur>.corp.intra" stays visible, so the user sees what to replace.
        if (!string.IsNullOrWhiteSpace(template.AddressPattern) && template.AddressPattern != EntryTemplate.ServerPlaceholder)
        {
            entry.TargetAddress = template.AddressPattern;
        }

        return EditConnection(entry, workspace, keePass);
    }

    public bool ManageTemplates(Workspace workspace) => ManageTemplates(workspace, ownerOverride: null);

    private bool ManageTemplates(Workspace workspace, Window? ownerOverride) =>
        new TemplatesDialog(workspace) { Owner = ownerOverride ?? Owner }.ShowDialog() == true;

    public bool SettingsAskedJournal { get; private set; }

    public UserSettings? EditSettings(UserSettings settings, List<UserVariable> variables, Workspace workspace, Func<KeePassDatabase, Task<KeePassTree?>> listKeePass, IKeeperSession keeper, string? page = null)
    {
        // Opened from an entry's form too ("Gérer…" next to the Identifiants): above that form.
        var dialog = new SettingsDialog(settings, variables, workspace, listKeePass, keeper) { Owner = TopWindow.Find() ?? Owner };
        SettingsAskedJournal = false;
        if (page is not null)
        {
            // "KeePass:<id>" = the KeePass page on those Identifiants ("Keeper:<id>" on Keeper's).
            var cut = page.IndexOf(':');
            var name = cut < 0 ? page : page[..cut];
            dialog.ShowPage(name);
            if (cut > 0)
            {
                if (name == "Keeper")
                {
                    dialog.SelectKeeperItem(page[(cut + 1)..]);
                }
                else
                {
                    dialog.SelectKeePassItem(page[(cut + 1)..]);
                }
            }
        }

        var result = dialog.ShowDialog() == true ? settings : null;
        SettingsAskedJournal = dialog.OpenJournalAsked;
        return result;
    }

    public Adm.Core.Pvwa.PvwaSignIn? SignInPvwa(string pvwaUrl, string startUrl, bool samlApiLogon)
    {
        // Never sign in over http: the SAML answer and the session token would travel in clear.
        foreach (var url in new[] { pvwaUrl, startUrl }.Where(u => !string.IsNullOrWhiteSpace(u)))
        {
            if (!Adm.Core.Pvwa.PvwaClient.IsHttps(url))
            {
                AdmLog.Error(LogCategory.Security, "Connexion PVWA refusée : adresse non https dans la configuration IT.");
                ShowError(Loc.F("Pvwa_NotHttps", url.Trim()));
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(pvwaUrl))
        {
            AdmLog.Error(LogCategory.Config, "Connexion PVWA impossible : aucune URL PVWA.");
            ShowError(Loc.F("Pvwa_NotHttps", "?"));
            return null;
        }

        AdmLog.Info(LogCategory.Pvwa, "Connexion au PVWA (SSO) demandée.");
        var window = new PvwaLoginWindow(pvwaUrl, startUrl, samlApiLogon) { Owner = Owner };
        if (window.ShowDialog() == true && window.Token is { } token)
        {
            AdmLog.Info(LogCategory.Pvwa, "Connecté au PVWA.");
            return new Adm.Core.Pvwa.PvwaSignIn(token, window.Cookies, window.Headers);
        }

        AdmLog.Info(LogCategory.Pvwa, "Connexion au PVWA annulée ou en échec.");
        return null;
    }

    public (Adm.Core.Pvwa.PvwaSupportAccount Account, bool Remember)? PickPvwaAccount(string entryName, string info, string search, IReadOnlyList<Adm.Core.Pvwa.PvwaSupportAccount> accounts)
    {
        var dialog = new PvwaAccountDialog(entryName, info, search, accounts, remember: true) { Owner = Owner };
        return dialog.ShowDialog() == true && dialog.Selected is { } picked ? (picked, dialog.Remember) : null;
    }

    public string? AskEmergencyReason(bool connect, string subtitle, string initial)
    {
        var dialog = new EmergencyReasonDialog(
            Loc.T(connect ? "Emergency_ConnectTitle" : "Emergency_PasswordTitle"),
            subtitle,
            Loc.T(connect ? "Emergency_Connect" : "Emergency_ShowPassword"),
            connect ? "\uE768" : "\uE8D7",
            initial)
        { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Reason : null;
    }

    public string? AskKdbxPath()
    {
        var dialog = new KdbxPathDialog { Owner = TopWindow.Find() ?? Owner };
        return dialog.ShowDialog() == true ? dialog.Path : null;
    }

    public void ShowEmergencyPassword(string userName, string address, string password, string reason) =>
        new EmergencyPasswordDialog(userName, address, password, reason) { Owner = Owner }.ShowDialog();

    public (ConnectionEntry Entry, bool Save)? QuickServer(Workspace workspace, Guid? folderId, string server, bool linux)
    {
        var dialog = new QuickConnectDialog(workspace, folderId, server, linux) { Owner = Owner };
        return dialog.ShowDialog() == true && dialog.Entry is { } entry ? (entry, dialog.Save) : null;
    }

    public string? AskText(string title, string label, string initial)
    {
        var dialog = new TextPromptDialog(title, label, initial) { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    public MoveTarget? ChooseFolder(Workspace workspace, IReadOnlyList<Entry> entries)
    {
        var dialog = new MoveDialog(workspace, entries) { Owner = Owner };
        return dialog.ShowDialog() == true ? new MoveTarget(dialog.FolderId) : null;
    }

    public void ShowPassword(string entryName, string userName, string password) =>
        new PasswordViewDialog(entryName, userName, password) { Owner = Owner }.ShowDialog();

    public KeePassEntryRef? PickKeePassEntry(KeePassTree tree, string forName, string kdbxPath, Func<Task<KeePassTree?>> reload, string? selectedUuid, bool keeper = false)
    {
        var dialog = new KeePassPickerDialog(tree, forName, kdbxPath, reload, selectedUuid, keeper) { Owner = TopWindow.Find() ?? Owner };
        return dialog.ShowDialog() == true ? dialog.Selected : null;
    }

    public bool SignInKeeper(Adm.Core.Keeper.KeeperClient client, string email)
    {
        AdmLog.Info(LogCategory.Keeper, "Ouverture du coffre Keeper demandée.");
        var window = new KeeperLoginWindow(client, email) { Owner = TopWindow.Find() ?? Owner };
        var opened = window.ShowDialog() == true;
        AdmLog.Info(LogCategory.Keeper, opened ? "Coffre Keeper ouvert." : "Ouverture du coffre Keeper annulée ou en échec.");
        return opened;
    }

    public KeePassEntryRef? ChooseKeePassAccount(KeePassCredential credential, string databaseName, string forName)
    {
        var dialog = new KeePassAccountDialog(credential, databaseName, forName) { Owner = TopWindow.Find() ?? Owner };
        return dialog.ShowDialog() == true ? dialog.Selected : null;
    }

    public PsmPasswordAnswer? AskPsmPassword(string platformName, string target, string psmHost, string userName)
    {
        var dialog = new PsmPasswordDialog(platformName, target, psmHost, userName) { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Answer : null;
    }

    public bool? AskYesNoCancel(string message) =>
        TopWindow.Show(message, "ADM", MessageBoxButton.YesNoCancel, MessageBoxImage.Question) switch
        {
            MessageBoxResult.Yes => true,
            MessageBoxResult.No => false,
            _ => null,
        };

    public bool Confirm(string message) =>
        TopWindow.Show(message, "ADM", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;

    public void ShowError(string message) =>
        TopWindow.Show(message, "ADM", MessageBoxButton.OK, MessageBoxImage.Warning);

    public void ShowInfo(string message) =>
        TopWindow.Show(message, "ADM", MessageBoxButton.OK, MessageBoxImage.Information);

    public string[]? OpenFiles(string filter, bool multiple)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = filter, Multiselect = multiple, CheckFileExists = true };
        return dialog.ShowDialog(Owner) == true ? dialog.FileNames : null;
    }

    public string? SaveFile(string filter, string defaultName)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = defaultName, OverwritePrompt = true, AddExtension = true };
        return dialog.ShowDialog(Owner) == true ? dialog.FileName : null;
    }
}
