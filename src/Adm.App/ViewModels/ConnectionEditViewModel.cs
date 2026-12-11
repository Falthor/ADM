using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;
using Adm.Core.Pvwa;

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


    public ConnectionEditViewModel(ConnectionEntry entry, Workspace workspace, IKeePassAccess keePass)
    {
        Entry = entry;
        _workspace = workspace;
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Preview) or nameof(Name))
            {
                OnPropertyChanged(nameof(AccountHint));
                OnPropertyChanged(nameof(AddressHint));
            }
        };
        AccountChoices = workspace.AccountVariables(VariableSystem.Windows)
            .Select(v => new AccountChoice(v.Token, v.Value))
            .ToList();
        Folders = ChoiceLists.Folders(workspace);
        RdpSettings = new RdpSettingsViewModel(entry.Options, () => ChoiceLists.InheritedRdp(_workspace, Entry.ParentId), o => Entry.Options = o);
        Appearance = new AppearanceViewModel(EntryIcons.Kind(entry), entry.IconColor, () => EntryIcons.AutoColor(Entry), c => Entry.IconColor = c)
        {
            Colors = new EntryColorsViewModel(entry, workspace),
        };
        RefreshFolderDependent();
    }

    public ConnectionEntry Entry { get; }

    public Workspace Workspace => _workspace;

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

    public string IconKind => EntryIcons.Kind(Entry);

    /// <summary>PSM-SSH: a Linux server, field "Compte # adresse" with the CyberArk search.</summary>
    public bool IsSsh => Entry.Protocol == ConnectionProtocol.Ssh;

    /// <summary>PSM-RDP: Windows server, "Compte de support" with the CyberArk search.</summary>
    public bool IsRdp => Entry.Protocol == ConnectionProtocol.Rdp;

    /// <summary>vSphere entry: component fixed to PSM-VSPHERE, "Compte vSphere" without search.</summary>
    public bool IsVSphere => Entry.Protocol == ConnectionProtocol.VSphere;

    /// <summary>Component list (PSM-RDP / PSM-SSH) of a CyberArk PSM entry; a vSphere entry shows its fixed component instead.</summary>
    public bool CanChooseComponent => !IsVSphere;

    /// <summary>Type shown in the title bar.</summary>
    public string EntryTypeLabel => Loc.T(IsVSphere ? "EntryType_VSphere" : "EntryType_Psm");

    /// <summary>Grey text of an empty account field: the folder's account it inherits ("Hérité de Lyon : lin_ops#067890_D").</summary>
    public string AccountPlaceholder
    {
        get
        {
            var (account, from) = _workspace.InheritedAccount(Entry.ParentId, Entry.Protocol);
            return from is null
                ? (IsSsh ? Loc.T("Ssh_AccountPlaceholder") : IsVSphere ? Loc.T("VSphere_AccountPlaceholder") : string.Empty)
                : Loc.F("Connection_InheritedAccount", from.Name, account);
        }
    }

    public Guid? FolderId
    {
        get => Entry.ParentId;
        set
        {
            Entry.ParentId = value;
            OnPropertyChanged();
            RefreshFolderDependent();
            OnPropertyChanged(nameof(AccountPlaceholder));
            RefreshSupportSearch();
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
            OnPropertyChanged(nameof(IsSsh));
            OnPropertyChanged(nameof(IsRdp));
            OnPropertyChanged(nameof(IconKind));
            OnPropertyChanged(nameof(AccountPlaceholder));
            OnPropertyChanged(nameof(Preview));
            Appearance.Refresh();
        }
    }

    public string? PlatformId
    {
        get => Entry.PlatformId;
        set { Entry.PlatformId = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsPlatformInherited)); OnPropertyChanged(nameof(Preview)); RefreshSupportSearch(); Appearance?.Refresh(); }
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

    /// <summary>Platform of the entry (its own or the folder's) uses "PVWA (SSO)".</summary>
    private bool IsPvwaPlatform => _workspace.Resolve(Entry).Platform is { } platform && SupportAccountSearch.IsPvwaPlatform(platform.Id);

    /// <summary>Loupe of "Support account": dimmed while the PVWA session is closed (classic PSM entries).</summary>
    public double SupportSearchOpacity => SupportAccountSearch.IsConnected() || IsPvwaPlatform ? 1 : 0.45;

    public string SupportSearchToolTip => SupportAccountSearch.ToolTip(SupportAccountSearch.FolderDomain(_workspace, Entry.ParentId), IsPvwaPlatform);

    /// <summary>The PVWA session was opened or closed, or the folder/platform changed.</summary>
    public void RefreshSupportSearch()
    {
        OnPropertyChanged(nameof(SupportSearchOpacity));
        OnPropertyChanged(nameof(SupportSearchToolTip));
    }

    /// <summary>Loupe: search the account in CyberArk and write it in the field (and remember it for "PVWA (SSO)").</summary>
    public RelayCommand SearchSupportCommand => _searchSupport ??= new RelayCommand(async _ =>
    {
        var platform = _workspace.Resolve(Entry).Platform;
        var pvwa = platform is not null && SupportAccountSearch.IsPvwaPlatform(platform.Id);
        var owner = System.Windows.Application.Current.Windows.OfType<System.Windows.Window>().FirstOrDefault(w => w.IsActive);
        var pick = await SupportAccountSearch.PickAsync(owner, SupportAccountSearch.FolderDomain(_workspace, Entry.ParentId), Entry.Account, pvwa, platform?.PvwaUrl);
        RefreshSupportSearch();
        if (pick is null)
        {
            return;
        }

        Account = pick.Value;
        if (pvwa)
        {
            // Chosen here: used as is at the connection, no second search.
            var chosen = pick.Account.Account;
            Entry.PvwaAccountId = chosen.Id;
            Entry.PvwaAccountLabel = $"{chosen.UserName} @ {chosen.Address} · {chosen.SafeName}";
            Entry.PvwaAccountKey = PvwaSupport.RememberKey(chosen.UserName, chosen.Address);
            OnPropertyChanged(nameof(HasRememberedPvwa));
            OnPropertyChanged(nameof(RememberedPvwaText));
        }
    });

    private RelayCommand? _searchSupport;

    /// <summary>"Changer…" of the remembered PVWA account: the search (Windows), or forget it so the next connection asks again (vSphere: no search here).</summary>
    public RelayCommand ChangePvwaCommand => _changePvwa ??= new RelayCommand(p =>
    {
        if (!IsVSphere)
        {
            SearchSupportCommand.Execute(p);
            return;
        }

        Entry.PvwaAccountId = null;
        Entry.PvwaAccountLabel = null;
        Entry.PvwaAccountKey = null;
        OnPropertyChanged(nameof(HasRememberedPvwa));
        OnPropertyChanged(nameof(RememberedPvwaText));
    });

    private RelayCommand? _changePvwa;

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
            if (resolved.IsValid && resolved.UsesPsmp)
            {
                return $"{Loc.T("Ssh_PreviewLogin")}@{resolved.Account}@{resolved.TargetAddress}@{resolved.Platform!.PsmpHost}{Environment.NewLine}"
                    + Loc.F("Ssh_PreviewVia", resolved.Platform.Name);
            }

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

        if (string.IsNullOrWhiteSpace(Entry.Account) && _workspace.InheritedAccount(Entry.ParentId, Entry.Protocol).From is null)
        {
            errors.Add(Loc.T(IsSsh ? "Problem_EmptySshAccount" : IsVSphere ? "Problem_EmptyVSphereAccount" : "Error_AccountRequired"));
        }
        else if (IsSsh && Entry.Account.Trim().Length > 0 && !Entry.Account.Contains('$') && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(Entry.Account))
        {
            errors.Add(Loc.F("Problem_BadSshAccount", Entry.Account.Trim()));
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
        Appearance?.Colors?.Refresh();
        OnPropertyChanged(nameof(Preview));
    }
}
