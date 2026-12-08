using System.Windows;
using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Commands of the tree's right-click menu (like RDM): add, duplicate, rename, move, clipboard, credentials.</summary>
public sealed partial class MainViewModel
{
    private Guid? _copiedId;

    private enum CredentialPart
    {
        Both,
        UserName,
        Password,
    }

    public RelayCommand AddEntryCommand { get; }

    /// <summary>"Ajouter ▸ Session…": the add window opened on the Session category.</summary>
    public RelayCommand NewSessionCommand { get; }

    public RelayCommand RenameCommand { get; }

    public RelayCommand MoveCommand { get; }

    public RelayCommand PropertiesCommand { get; }

    public RelayCommand CopyEntryCommand { get; }

    public RelayCommand PasteEntryCommand { get; }

    public RelayCommand CopyNameCommand { get; }

    public RelayCommand CopyHostCommand { get; }

    public RelayCommand CopyCredentialsCommand { get; }

    public RelayCommand CopyUserNameCommand { get; }

    public RelayCommand CopyPasswordCommand { get; }

    public RelayCommand ShowPasswordCommand { get; }

    /// <summary>Shortcut of each action, shown on the right of the menu items ("Gestures[Edit]").</summary>
    public IReadOnlyDictionary<string, string> Gestures =>
        Enum.GetValues<ShortcutAction>().ToDictionary(a => a.ToString(), a => KeyGestures.Display(Shortcuts.Effective(_settings, a)));

    /// <summary>"Ajouter aux favoris" or "Retirer des favoris" for the selected item.</summary>
    public string FavoriteMenuLabel => SelectedEntry?.IsFavorite == true ? Loc.T("Menu_RemoveFavorite") : Loc.T("Menu_AddFavorite");

    /// <summary>True when the selected item is a connection (the menu then starts with "Se connecter").</summary>
    public bool IsSessionSelected => SelectedEntry is SessionEntry;

    public bool IsFolderSelected => SelectedEntry is FolderEntry;

    /// <summary>Called when the context menu opens: labels that depend on the selection.</summary>
    public void OnContextMenuOpening()
    {
        OnPropertyChanged(nameof(FavoriteMenuLabel));
        OnPropertyChanged(nameof(IsSessionSelected));
        OnPropertyChanged(nameof(IsSelectedSessionOpen));
        OnPropertyChanged(nameof(ShowConnectItem));
        OnPropertyChanged(nameof(IsFolderSelected));
    }

    private void DuplicateFolder(FolderEntry folder)
    {
        var withContents = false;
        var count = _workspace.Descendants(folder.Id).Count;
        if (count > 0)
        {
            var answer = _dialogs.AskYesNoCancel(Loc.F("Duplicate_FolderContents", folder.Name, count));
            if (answer is null)
            {
                return;
            }

            withContents = answer.Value;
        }

        var copy = EntryCloner.Clone(folder);
        copy.Id = Guid.NewGuid();
        copy.Name = Loc.F("Common_CopyName", folder.Name);
        copy.IsFavorite = false;
        var edited = _dialogs.EditFolder(copy, _workspace, _settings.PersonalCredentials, _keePassAccess);
        if (edited is null)
        {
            return;
        }

        _workspace.Data.Entries.Add(edited);
        if (withContents)
        {
            _workspace.Data.Entries.AddRange(_workspace.CopyContents(folder.Id, edited.Id));
            _expanded.Add(edited.Id);
        }

        SaveAndRefresh(edited.Id);
    }

    private void Rename()
    {
        if (SelectedEntry is not { } entry)
        {
            return;
        }

        var name = _dialogs.AskText(Loc.T("Rename_Title"), Loc.T("Nom"), entry.Name)?.Trim();
        if (!string.IsNullOrEmpty(name) && name != entry.Name)
        {
            entry.Name = name;
            SaveAndRefresh(entry.Id);
        }
    }

    private void MoveEntry()
    {
        if (SelectedEntry is not { } entry || _dialogs.ChooseFolder(_workspace, entry) is not { } target)
        {
            return;
        }

        if (!_workspace.Move(entry, target.FolderId))
        {
            _dialogs.ShowError(Loc.T("Move_IntoItself"));
            return;
        }

        if (target.FolderId is { } parent)
        {
            _expanded.Add(parent);
        }

        SaveAndRefresh(entry.Id);
    }

    private void CopyEntry()
    {
        if (SelectedEntry is { } entry)
        {
            _copiedId = entry.Id;
            Status = Loc.F("Clipboard_EntryCopied", entry.Name);
        }
    }

    private void PasteEntry()
    {
        if (_copiedId is not { } id || _workspace.Find(id) is not { } source)
        {
            return;
        }

        var parent = CurrentFolderId;
        if (parent is { } p)
        {
            _expanded.Add(p);
        }

        var copy = _workspace.Paste(source, parent);
        SaveAndRefresh(copy.Id);
    }

    private void CopyText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        try
        {
            Clipboard.SetText(text);
            Status = Loc.T("Clipboard_Copied");
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // Clipboard held by another program: nothing copied.
        }
    }

    private async Task CopyCredentialsAsync(CredentialPart part)
    {
        if (await ReadRdpCredentialsAsync() is not { } credentials)
        {
            return;
        }

        switch (part)
        {
            case CredentialPart.UserName:
                CopyText(credentials.UserName);
                break;
            case CredentialPart.Password:
                SecretClipboard.Copy(credentials.Password);
                Status = Loc.T("Clipboard_PasswordCopied");
                break;
            default:
                SecretClipboard.Copy(credentials.UserName + Environment.NewLine + credentials.Password);
                Status = Loc.T("Clipboard_PasswordCopied");
                break;
        }
    }

    private async Task ShowPasswordAsync()
    {
        if (SelectedEntry is RdpEntry entry && await ReadRdpCredentialsAsync() is { } credentials)
        {
            _dialogs.ShowPassword(entry.Name, credentials.UserName, credentials.Password);
        }
    }

    /// <summary>Login and password of the selected RDP entry (entry, folder, personal or KeePass); null after an error.</summary>
    private async Task<(string UserName, string Password)?> ReadRdpCredentialsAsync()
    {
        if (SelectedEntry is not RdpEntry entry)
        {
            return null;
        }

        var resolved = _workspace.Resolve(entry);
        if (resolved.Credentials is not { } credentials)
        {
            _dialogs.ShowError(Loc.T("Problem_NoInheritedCredentials"));
            return null;
        }

        string? userName;
        string? password;
        switch (credentials.Mode)
        {
            case CredentialMode.LoginPassword:
                userName = resolved.UserName;
                password = Secrets.Unprotect(credentials.ProtectedPassword);
                break;
            case CredentialMode.Personal:
                userName = _settings.PersonalCredentials.UserName;
                password = Secrets.Unprotect(_settings.PersonalCredentials.ProtectedPassword);
                if (string.IsNullOrWhiteSpace(userName))
                {
                    _dialogs.ShowError(Loc.T("Cred_PersonalNotSet"));
                    return null;
                }

                break;
            default:
                if (credentials.KeePassEntry is null)
                {
                    _dialogs.ShowError(Loc.T("Problem_NoKeePassEntry"));
                    return null;
                }

                var read = await _keePassAccess.ReadAsync(credentials.KeePassEntry);
                if (read is null)
                {
                    return null;
                }

                userName = read.Credential.UserName;
                password = read.Credential.Password;
                break;
        }

        if (password is null)
        {
            _dialogs.ShowError(Loc.F("Main_PasswordUnreadable", entry.Name));
            return null;
        }

        return (userName ?? string.Empty, password);
    }
}
