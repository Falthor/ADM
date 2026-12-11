using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>One template in the template manager (a copy: the manager saves on OK).</summary>
public sealed class TemplateEditViewModel : ObservableObject
{
    public TemplateEditViewModel(EntryTemplate template, Workspace workspace)
    {
        Template = template;
        Folders = ChoiceLists.Folders(workspace);
        PlatformChoices = ChoiceLists.ForTemplate(workspace);
        AccountChoices = workspace.Variables.Where(v => v.Name != "USER").Select(v => v.Token).ToList();
        RdpSettings = new RdpSettingsViewModel(template.Options, () => (new RdpOptions(), Loc.T("Rdp_SourceNewEntryFolder")), o => template.Options = o);
        PlatformName = template.PlatformId is null ? Loc.T("Template_InheritsFolder") : workspace.FindPlatform(template.PlatformId)?.Name ?? template.PlatformId;
    }

    public EntryTemplate Template { get; }

    public IReadOnlyList<FolderChoice> Folders { get; }

    public IReadOnlyList<PlatformChoice> PlatformChoices { get; }

    public IReadOnlyList<string> AccountChoices { get; }

    public IReadOnlyList<string> Components => ConnectionComponents.Supported;

    public string PlatformName { get; private set; }

    public string Summary => $"{Template.ConnectionComponent} · {PlatformName} · {Template.Account ?? Loc.T("Template_AnyAccount")}";

    public string Name
    {
        get => Template.Name;
        set { Template.Name = value; OnPropertyChanged(); }
    }

    /// <summary>Icon color; "" = default color of the type.</summary>
    public string IconColor
    {
        get => Template.IconColor;
        set { Template.IconColor = value ?? string.Empty; OnPropertyChanged(); OnPropertyChanged(nameof(IconBrush)); }
    }

    /// <summary>Color the header icon is drawn with.</summary>
    public string IconBrush => ThemeManager.Adapt(Template.IconColor is { Length: > 0 } c ? c : EntryIcons.DefaultColor(IconKind));

    public string IconKind => EntryIcons.Psm;

    public FolderChoice? SelectedFolder
    {
        get => Folders.FirstOrDefault(f => f.Id == Template.ParentId) ?? Folders[0];
        set => Template.ParentId = value?.Id;
    }

    /// <summary>PSM-RDP or PSM-SSH; sets the protocol.</summary>
    public string ConnectionComponent
    {
        get => Template.ConnectionComponent;
        set
        {
            Template.Protocol = ConnectionComponents.ProtocolOf(value);
            OnPropertyChanged(nameof(Summary));
        }
    }

    public PlatformChoice? SelectedPlatform
    {
        get => PlatformChoices.FirstOrDefault(p => p.Id == Template.PlatformId) ?? PlatformChoices[0];
        set
        {
            Template.PlatformId = value?.Id;
            PlatformName = value?.Id is null ? Loc.T("Template_InheritsFolder") : value.Label;
            OnPropertyChanged(nameof(Summary));
        }
    }

    /// <summary>Empty = ask when the entry is created.</summary>
    public string Account
    {
        get => Template.Account ?? string.Empty;
        set
        {
            Template.Account = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            OnPropertyChanged(nameof(Summary));
        }
    }

    public string AddressPattern
    {
        get => Template.AddressPattern;
        set => Template.AddressPattern = value;
    }

    public RdpSettingsViewModel RdpSettings { get; }
}
