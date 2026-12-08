using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>Edits a copy of a direct RDP entry (host, credentials, RDP settings).</summary>
public sealed class RdpEditViewModel : ObservableObject
{
    public RdpEditViewModel(RdpEntry entry, Workspace workspace, PersonalCredentials personal, IKeePassAccess keePass)
    {
        Entry = entry;
        Workspace = workspace;
        Folders = ChoiceLists.Folders(workspace);
        Credentials = new CredentialsViewModel(entry.Credentials, isFolder: false, () => workspace.InheritedCredentials(Entry.ParentId), personal, keePass);
        RdpSettings = new RdpSettingsViewModel(entry.Options, () => ChoiceLists.InheritedRdp(Workspace, Entry.ParentId), o => Entry.Options = o);
    }

    public RdpEntry Entry { get; }

    public Workspace Workspace { get; }

    public IReadOnlyList<IconChoice> Icons => IconGlyphs.Choices;

    public IReadOnlyList<FolderChoice> Folders { get; }

    public CredentialsViewModel Credentials { get; }

    public RdpSettingsViewModel RdpSettings { get; }

    public string Name
    {
        get => Entry.Name;
        set { Entry.Name = value; OnPropertyChanged(); }
    }

    public string Host
    {
        get => Entry.Host;
        set { Entry.Host = value; OnPropertyChanged(); OnPropertyChanged(nameof(Preview)); }
    }

    public string Icon
    {
        get => EntryIcons.Effective(Entry);
        set { Entry.Icon = value; OnPropertyChanged(); }
    }

    public string Description
    {
        get => Entry.Description;
        set { Entry.Description = value; OnPropertyChanged(); }
    }

    public FolderChoice? SelectedFolder
    {
        get => Folders.FirstOrDefault(f => f.Id == Entry.ParentId);
        set
        {
            if (value is not null)
            {
                Entry.ParentId = value.Id;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FolderPath));
                OnPropertyChanged(nameof(Preview));
                Credentials.RefreshInherited();
                RdpSettings.Refresh();
            }
        }
    }

    public string FolderPath => Entry.ParentId is null ? Loc.T("Common_Root") : Workspace.FolderPath(Entry.ParentId).Replace("\\", " › ");

    /// <summary>"srv-lab01.lab.local:3389" after variables.</summary>
    public string Preview
    {
        get
        {
            var host = Workspace.Expand(Entry.Host, Entry.ParentId, out var missing);
            return missing.Count > 0
                ? Loc.F("Rdp_PreviewMissing", string.Join(", ", missing.Select(m => $"${m}$")))
                : $"{host}:{RdpEntry.Port}";
        }
    }

    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Entry.Name))
        {
            errors.Add(Loc.T("Error_NameRequired"));
        }

        if (string.IsNullOrWhiteSpace(Entry.Host))
        {
            errors.Add(Loc.T("Problem_EmptyHost"));
        }

        if (Credentials.Validate() is { } credentials)
        {
            errors.Add(credentials);
        }

        return errors;
    }

    /// <summary>Writes the edited credentials into the entry (password encrypted).</summary>
    public void Apply()
    {
        Entry.Name = Entry.Name.Trim();
        Entry.Host = Entry.Host.Trim();
        Entry.Credentials = Credentials.ToSettings();
    }
}
