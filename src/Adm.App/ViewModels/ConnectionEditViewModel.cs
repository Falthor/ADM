using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>Account suggestion: a variable shown with its current value.</summary>
public sealed record AccountChoice(string Token, string Value)
{
    public override string ToString() => Token;
}

/// <summary>Edits a copy of a connection with a live preview of what will be sent to the PSM.</summary>
public sealed class ConnectionEditViewModel : ObservableObject
{
    private readonly Workspace _workspace;
    private List<PlatformChoice> _platformChoices = new();
    private List<AccountChoice> _accountChoices = new();

    private readonly IKeePassAccess _keePass;
    private System.ComponentModel.ICollectionView _psmLoginChoices = null!;
    private List<KeePassCredentialChoice> _psmLoginList = new();

    public ConnectionEditViewModel(ConnectionEntry entry, Workspace workspace, IKeePassAccess keePass, string? templateName)
    {
        Entry = entry;
        _workspace = workspace;
        _keePass = keePass;
        ManagePsmLoginCommand = new RelayCommand(_ => ManagePsmLogin());
        LoadPsmLoginChoices();
        TemplateName = templateName;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Preview) or nameof(Name))
            {
                OnPropertyChanged(nameof(AccountHint));
                OnPropertyChanged(nameof(AddressHint));
            }
        };
        AccountChoices = workspace.Variables
            .Where(v => v.Name != "USER")
            .Select(v => new AccountChoice(v.Token, v.Value))
            .ToList();
        Folders = ChoiceLists.Folders(workspace);
        RdpSettings = new RdpSettingsViewModel(entry.Options, () => ChoiceLists.InheritedRdp(_workspace, Entry.ParentId), o => Entry.Options = o);
        Appearance = new AppearanceViewModel(EntryIcons.Psm, entry.IconColor, () => EntryIcons.AutoColor(Entry), () => EntryIcons.AutoKey(Entry), c => Entry.IconColor = c);
        RefreshFolderDependent();
    }

    public ConnectionEntry Entry { get; }

    /// <summary>
    /// "Login PSM": the platform's (default) or KeePass Identifiants for this entry only
    /// (RDM entries that had their own KeePass credential).
    /// </summary>
    public System.ComponentModel.ICollectionView PsmLoginChoices
    {
        get => _psmLoginChoices;
        private set => Set(ref _psmLoginChoices, value);
    }

    public KeePassCredentialChoice? SelectedPsmLogin
    {
        get => _psmLoginList.FirstOrDefault(c => c.Id == Entry.PsmCredentialId) ?? _psmLoginList[0];
        set
        {
            if (value is not null && value.Id != Entry.PsmCredentialId)
            {
                Entry.PsmCredentialId = value.Id;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PsmLoginHint));
            }
        }
    }

    public string PsmLoginHint => Entry.PsmCredentialId is null
        ? Loc.T("Connection_PsmLoginPlatformHint")
        : _keePass.NameOf(Entry.PsmCredentialId) is null ? Loc.T("KpCred_NotFound") : Loc.T("Connection_PsmLoginOwnHint");

    public RelayCommand ManagePsmLoginCommand { get; }

    private void LoadPsmLoginChoices()
    {
        _psmLoginList = new List<KeePassCredentialChoice> { new(null, Loc.T("Connection_PsmLoginPlatform"), string.Empty, string.Empty) };
        _psmLoginList.AddRange(_keePass.PsmChoices());
        PsmLoginChoices = KeePassCredentialChoice.Grouped(_psmLoginList);
        OnPropertyChanged(nameof(SelectedPsmLogin));
        OnPropertyChanged(nameof(PsmLoginHint));
    }

    private void ManagePsmLogin()
    {
        if (_psmLoginList.FirstOrDefault(c => c.Id == Entry.PsmCredentialId) is { IsKeeper: true })
        {
            _keePass.ManageKeeper(Entry.PsmCredentialId);
        }
        else
        {
            _keePass.Manage(Entry.PsmCredentialId);
        }

        LoadPsmLoginChoices();
    }

    public Workspace Workspace => _workspace;

    public string? TemplateName { get; }

    public bool HasTemplate => !string.IsNullOrEmpty(TemplateName);

    public string TemplateBanner => Loc.F("Connection_FromTemplate", TemplateName);

    public IReadOnlyList<FolderChoice> Folders { get; }

    public IReadOnlyList<string> Components => ConnectionComponents.All;

    public IReadOnlyList<PlatformChoice> PlatformChoices
    {
        get => _platformChoices;
        private set => Set(ref _platformChoices, value.ToList());
    }

    public IReadOnlyList<AccountChoice> AccountChoices
    {
        get => _accountChoices;
        private set => Set(ref _accountChoices, value.ToList());
    }

    public string Name
    {
        get => Entry.Name;
        set { Entry.Name = value; OnPropertyChanged(); }
    }

    /// <summary>Star of the title bar: the entry is in the favorites.</summary>
    public bool IsFavorite
    {
        get => Entry.IsFavorite;
        set { Entry.IsFavorite = value; OnPropertyChanged(); }
    }

    /// <summary>"Apparence" page: icon color, "" = Automatique (color of the login method).</summary>
    public AppearanceViewModel Appearance { get; }

    public string IconKind => EntryIcons.Psm;

    public Guid? FolderId
    {
        get => Entry.ParentId;
        set
        {
            Entry.ParentId = value;
            OnPropertyChanged();
            RefreshFolderDependent();
            Appearance.Refresh();
        }
    }

    /// <summary>PSM-RDP or PSM-SSH; sets the protocol.</summary>
    public string ConnectionComponent
    {
        get => Entry.ConnectionComponent;
        set
        {
            Entry.Protocol = ConnectionComponents.ProtocolOf(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(Preview));
        }
    }

    public string? PlatformId
    {
        get => Entry.PlatformId;
        set { Entry.PlatformId = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsPlatformInherited)); OnPropertyChanged(nameof(Preview)); Appearance?.Refresh(); }
    }

    public bool IsPlatformInherited => Entry.PlatformId is null;

    /// <summary>Location shown in the title bar ("Développement › corp.intraxa").</summary>
    public string FolderPath => Entry.ParentId is null ? Loc.T("Common_Root") : Workspace.FolderPath(Entry.ParentId).Replace("\\", " › ", StringComparison.Ordinal);

    /// <summary>Combo binding: choices with a null id (root, inherit) cannot be matched by SelectedValue.</summary>
    public FolderChoice? SelectedFolder
    {
        get => Folders.FirstOrDefault(f => f.Id == Entry.ParentId);
        set
        {
            if (value is not null)
            {
                FolderId = value.Id;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FolderPath));
            }
        }
    }

    public PlatformChoice? SelectedPlatform
    {
        get => PlatformChoices.FirstOrDefault(p => p.Id == Entry.PlatformId);
        set
        {
            if (value is not null)
            {
                PlatformId = value.Id;
                OnPropertyChanged();
            }
        }
    }

    public string Account
    {
        get => Entry.Account;
        set { Entry.Account = value ?? string.Empty; OnPropertyChanged(); OnPropertyChanged(nameof(Preview)); }
    }

    public string TargetAddress
    {
        get => Entry.TargetAddress;
        set { Entry.TargetAddress = value; OnPropertyChanged(); OnPropertyChanged(nameof(Preview)); }
    }

    public RdpSettingsViewModel RdpSettings { get; }

    /// <summary>"PVWA (SSO)": support account remembered at a previous connection.</summary>
    public bool HasRememberedPvwa => !string.IsNullOrEmpty(Entry.PvwaAccountId);

    public string RememberedPvwaText => Loc.F("Connection_PvwaRemembered", Entry.PvwaAccountLabel ?? string.Empty);

    /// <summary>"Changer…": forgets the account, the next connection searches again (list if several).</summary>
    public RelayCommand ForgetPvwaCommand => _forgetPvwa ??= new RelayCommand(_ =>
    {
        Entry.PvwaAccountId = null;
        Entry.PvwaAccountLabel = null;
        Entry.PvwaAccountKey = null;
        OnPropertyChanged(nameof(HasRememberedPvwa));
    });

    private RelayCommand? _forgetPvwa;

    public string Description
    {
        get => Entry.Description;
        set => Entry.Description = value;
    }

    /// <summary>Resolved value shown on the right of the field ("→ adm-amaury"), when the text holds a variable.</summary>
    public string AccountHint => HintOf(Entry.Account);

    public string AddressHint => HintOf(Entry.TargetAddress);

    private string HintOf(string? text)
    {
        if (string.IsNullOrEmpty(text) || !text.Contains('$'))
        {
            return string.Empty;
        }

        var value = _workspace.Expand(text, Entry.ParentId, out var missing, Entry.Name);
        return missing.Count > 0 ? "→ ?" : $"→ {value}";
    }

    /// <summary>What will be sent, or why it cannot connect yet.</summary>
    public string Preview
    {
        get
        {
            var resolved = _workspace.Resolve(Entry);
            return resolved.IsValid
                ? $"psm /u {resolved.Account} /a {resolved.TargetAddress} /c {Entry.ConnectionComponent}{Environment.NewLine}via {resolved.Platform!.Name} ({resolved.Platform.PsmHost})"
                : string.Join(Environment.NewLine, resolved.Problems);
        }
    }

    public bool PreviewIsValid => _workspace.Resolve(Entry).IsValid;

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Entry.Name))
        {
            errors.Add(Loc.T("Error_NameRequired"));
        }

        if (string.IsNullOrWhiteSpace(Entry.TargetAddress))
        {
            errors.Add(Loc.T("Error_FqdnRequired"));
        }

        if (string.IsNullOrWhiteSpace(Entry.Account))
        {
            errors.Add(Loc.T("Error_AccountRequired"));
        }

        return errors;
    }

    private void RefreshFolderDependent()
    {
        var platform = Entry.PlatformId;
        PlatformChoices = ChoiceLists.ForConnection(_workspace, Entry.ParentId);
        Entry.PlatformId = platform;
        OnPropertyChanged(nameof(PlatformId));
        OnPropertyChanged(nameof(SelectedPlatform));
        RdpSettings?.Refresh();
        OnPropertyChanged(nameof(Preview));
    }
}
