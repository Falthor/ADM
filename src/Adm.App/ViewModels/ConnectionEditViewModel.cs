using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>Account suggestion: a variable shown with its current value.</summary>
public sealed record AccountChoice(string Token, string Value, string DefinedIn)
{
    public override string ToString() => Token;
}

/// <summary>Edits a copy of a connection with a live preview of what will be sent to the PSM.</summary>
public sealed class ConnectionEditViewModel : ObservableObject
{
    private readonly Workspace _workspace;
    private List<PlatformChoice> _platformChoices = new();
    private List<AccountChoice> _accountChoices = new();

    public ConnectionEditViewModel(ConnectionEntry entry, Workspace workspace, string? templateName)
    {
        Entry = entry;
        _workspace = workspace;
        TemplateName = templateName;
        Folders = ChoiceLists.Folders(workspace);
        RefreshFolderDependent();
    }

    public ConnectionEntry Entry { get; }

    public string? TemplateName { get; }

    public bool HasTemplate => !string.IsNullOrEmpty(TemplateName);

    public string TemplateBanner => $"Créée à partir du modèle « {TemplateName} »";

    public IReadOnlyList<IconChoice> Icons => IconGlyphs.Choices;

    public IReadOnlyList<FolderChoice> Folders { get; }

    public IReadOnlyList<ConnectionProtocol> Protocols { get; } = Enum.GetValues<ConnectionProtocol>();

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

    public string Icon
    {
        get => EntryIcons.Effective(Entry);
        set { Entry.Icon = value; OnPropertyChanged(); }
    }

    public Guid? FolderId
    {
        get => Entry.ParentId;
        set
        {
            Entry.ParentId = value;
            OnPropertyChanged();
            RefreshFolderDependent();
        }
    }

    public ConnectionProtocol Protocol
    {
        get => Entry.Protocol;
        set { Entry.Protocol = value; OnPropertyChanged(); OnPropertyChanged(nameof(Preview)); }
    }

    public string? PlatformId
    {
        get => Entry.PlatformId;
        set { Entry.PlatformId = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsPlatformInherited)); OnPropertyChanged(nameof(Preview)); }
    }

    public bool IsPlatformInherited => Entry.PlatformId is null;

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

    public string ConnectionComponent
    {
        get => Entry.ConnectionComponent;
        set { Entry.ConnectionComponent = value; OnPropertyChanged(); OnPropertyChanged(nameof(Preview)); }
    }

    public RdpOptions Options => Entry.Options;

    public string Description
    {
        get => Entry.Description;
        set => Entry.Description = value;
    }

    /// <summary>What will be sent, or why it cannot connect yet.</summary>
    public string Preview
    {
        get
        {
            var resolved = _workspace.Resolve(Entry);
            return resolved.IsValid
                ? $"psm /u {resolved.Account} /a {resolved.TargetAddress} /c {Entry.EffectiveConnectionComponent}{Environment.NewLine}via {resolved.Platform!.Name} ({resolved.Platform.PsmHost})"
                : string.Join(Environment.NewLine, resolved.Problems);
        }
    }

    public bool PreviewIsValid => _workspace.Resolve(Entry).IsValid;

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Entry.Name))
        {
            errors.Add("Le nom est obligatoire.");
        }

        if (string.IsNullOrWhiteSpace(Entry.TargetAddress))
        {
            errors.Add("Le FQDN du serveur cible est obligatoire.");
        }

        if (string.IsNullOrWhiteSpace(Entry.Account))
        {
            errors.Add("Le compte de support est obligatoire.");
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
        AccountChoices = _workspace.VisibleVariables(Entry.ParentId)
            .Select(v => new AccountChoice(v.Token, v.Value, v.DefinedIn))
            .ToList();
        OnPropertyChanged(nameof(Preview));
    }
}
