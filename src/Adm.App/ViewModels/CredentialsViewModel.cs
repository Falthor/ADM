using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>KeePass through the plugin, for the credential editors.</summary>
public interface IKeePassAccess
{
    /// <summary>Lets the user choose a KeePass entry in ADM's list (tree read from the plugin, no passwords).</summary>
    Task<KeePassEntryRef?> PickAsync(string? currentUuid = null);

    /// <summary>Reads an entry (login and password), to show it on demand.</summary>
    Task<BridgeEntry?> ReadAsync(KeePassEntryRef entry);
}

/// <summary>
/// The "Identifiants" field of an RDP entry or a folder, like RDM: login / password,
/// inherited, personal credentials, or a linked KeePass entry.
/// </summary>
public sealed class CredentialsViewModel : ObservableObject
{
    private readonly Func<(CredentialSettings? Credentials, FolderEntry? From)> _inherited;
    private readonly PersonalCredentials _personal;
    private readonly IKeePassAccess _keePass;
    private CredentialMode _mode;
    private string _userName;
    private string _password;
    private KeePassEntryRef? _keePassEntry;
    private string _revealedUser = string.Empty;
    private string _revealedPassword = string.Empty;
    private bool _isRevealed;
    private bool _busy;

    public CredentialsViewModel(CredentialSettings? source, bool isFolder, Func<(CredentialSettings? Credentials, FolderEntry? From)> inherited, PersonalCredentials personal, IKeePassAccess keePass)
    {
        source ??= new CredentialSettings();
        IsFolder = isFolder;
        _inherited = inherited;
        _personal = personal;
        _keePass = keePass;
        _mode = source.Mode;
        _userName = source.UserName;
        var password = Secrets.Unprotect(source.ProtectedPassword);
        PasswordUnreadable = password is null;
        _password = password ?? string.Empty;
        _keePassEntry = source.KeePassEntry;
        PickKeePassCommand = new RelayCommand(async _ => await PickKeePassAsync(), _ => !_busy);
        RevealCommand = new RelayCommand(async _ => await RevealAsync(), _ => !_busy);
    }

    public bool IsFolder { get; }

    /// <summary>Label of the first choice: "Hérité" for an entry, "Du dossier parent" for a folder.</summary>
    public string InheritedChoiceLabel => IsFolder ? Loc.T("Cred_FromParent") : Loc.T("Cred_Inherited");

    public CredentialMode Mode
    {
        get => _mode;
        set
        {
            if (Set(ref _mode, value))
            {
                IsRevealed = false;
                OnPropertyChanged(nameof(IsInherited));
                OnPropertyChanged(nameof(IsLoginPassword));
                OnPropertyChanged(nameof(IsPersonal));
                OnPropertyChanged(nameof(IsKeePass));
                OnPropertyChanged(nameof(InheritedText));
            }
        }
    }

    // Two-way bindings of the segmented choice.
    public bool IsInherited { get => Mode == CredentialMode.Inherited; set { if (value) Mode = CredentialMode.Inherited; } }

    public bool IsLoginPassword { get => Mode == CredentialMode.LoginPassword; set { if (value) Mode = CredentialMode.LoginPassword; } }

    public bool IsPersonal { get => Mode == CredentialMode.Personal; set { if (value) Mode = CredentialMode.Personal; } }

    public bool IsKeePass { get => Mode == CredentialMode.KeePass; set { if (value) Mode = CredentialMode.KeePass; } }

    public string UserName
    {
        get => _userName;
        set => Set(ref _userName, value);
    }

    public string Password
    {
        get => _password;
        set
        {
            if (Set(ref _password, value) && value.Length > 0)
            {
                PasswordUnreadable = false;
                OnPropertyChanged(nameof(PasswordUnreadable));
            }
        }
    }

    /// <summary>The stored password was encrypted for another Windows user or profile.</summary>
    public bool PasswordUnreadable { get; private set; }

    /// <summary>"Hérité de « Lab » : LAB\svc_admin", or why nothing is inherited.</summary>
    public string InheritedText
    {
        get
        {
            var (credentials, from) = _inherited();
            if (credentials is null || from is null)
            {
                return IsFolder ? Loc.T("Cred_FolderNoneAbove") : Loc.T("Cred_NoneInherited");
            }

            return Loc.F("Cred_InheritedFrom", from.Name, Describe(credentials));
        }
    }

    public string PersonalText => string.IsNullOrWhiteSpace(_personal.UserName)
        ? Loc.T("Cred_PersonalNotSet")
        : Loc.F("Cred_PersonalIs", _personal.UserName);

    public KeePassEntryRef? KeePassEntry
    {
        get => _keePassEntry;
        private set
        {
            Set(ref _keePassEntry, value);
            OnPropertyChanged(nameof(KeePassText));
        }
    }

    public string KeePassText => KeePassEntry is null ? Loc.T("Cred_KeePassNone") : Loc.F("Cred_KeePassLinked", KeePassEntry.Path);

    public RelayCommand PickKeePassCommand { get; }

    /// <summary>"Afficher" for personal or KeePass credentials.</summary>
    public RelayCommand RevealCommand { get; }

    public bool IsRevealed
    {
        get => _isRevealed;
        private set => Set(ref _isRevealed, value);
    }

    public string RevealedUser
    {
        get => _revealedUser;
        private set => Set(ref _revealedUser, value);
    }

    public string RevealedPassword
    {
        get => _revealedPassword;
        private set => Set(ref _revealedPassword, value);
    }

    /// <summary>Error to show, or null when the credentials can be saved.</summary>
    public string? Validate() => Mode switch
    {
        CredentialMode.LoginPassword when string.IsNullOrWhiteSpace(UserName) => Loc.T("Problem_EmptyLogin"),
        CredentialMode.KeePass when KeePassEntry is null => Loc.T("Problem_NoKeePassEntry"),
        _ => null,
    };

    /// <summary>The settings to store; the password is encrypted for the current Windows user.</summary>
    public CredentialSettings ToSettings() => new()
    {
        Mode = Mode,
        UserName = Mode == CredentialMode.LoginPassword ? UserName.Trim() : string.Empty,
        ProtectedPassword = Mode == CredentialMode.LoginPassword ? Secrets.Protect(Password) : string.Empty,
        KeePassEntry = Mode == CredentialMode.KeePass ? KeePassEntry : null,
    };

    public void RefreshInherited() => OnPropertyChanged(nameof(InheritedText));

    private static string Describe(CredentialSettings credentials) => credentials.Mode switch
    {
        CredentialMode.LoginPassword => credentials.UserName,
        CredentialMode.Personal => Loc.T("Cred_Personal"),
        CredentialMode.KeePass => credentials.KeePassEntry?.Path ?? Loc.T("Cred_KeePass"),
        _ => string.Empty,
    };

    private async Task PickKeePassAsync()
    {
        _busy = true;
        try
        {
            if (await _keePass.PickAsync(KeePassEntry?.Uuid) is { } picked)
            {
                KeePassEntry = picked;
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private async Task RevealAsync()
    {
        if (IsRevealed)
        {
            IsRevealed = false;
            return;
        }

        if (Mode == CredentialMode.Personal)
        {
            RevealedUser = _personal.UserName;
            RevealedPassword = Secrets.Unprotect(_personal.ProtectedPassword) ?? Loc.T("Cred_PasswordUnreadable");
            IsRevealed = true;
            return;
        }

        if (Mode == CredentialMode.KeePass && KeePassEntry is { } entry)
        {
            _busy = true;
            try
            {
                if (await _keePass.ReadAsync(entry) is { } read)
                {
                    RevealedUser = read.Credential.UserName;
                    RevealedPassword = read.Credential.Password;
                    IsRevealed = true;
                }
            }
            finally
            {
                _busy = false;
            }
        }
    }
}
