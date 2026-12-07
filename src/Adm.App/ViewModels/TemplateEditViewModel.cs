using Adm.App.Infrastructure;
using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>One template in the template manager (a copy: the manager saves on OK).</summary>
public sealed class TemplateEditViewModel : ObservableObject
{
    public TemplateEditViewModel(EntryTemplate template, Workspace workspace)
    {
        Template = template;
        Folders = ChoiceLists.Folders(workspace);
        PlatformChoices = ChoiceLists.ForTemplate(workspace);
        AccountChoices = workspace.Data.Entries.OfType<FolderEntry>()
            .SelectMany(f => f.Variables.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .Select(k => $"${k}$")
            .ToList();
        PlatformName = template.PlatformId is null ? "hérite du dossier" : workspace.FindPlatform(template.PlatformId)?.Name ?? template.PlatformId;
    }

    public EntryTemplate Template { get; }

    public bool IsTeam => Template.IsTeam;

    public bool IsEditable => !Template.IsTeam;

    public string Origin => IsTeam ? "Modèles de l'équipe (IT, lecture seule)" : "Mes modèles";

    public IReadOnlyList<FolderChoice> Folders { get; }

    public IReadOnlyList<PlatformChoice> PlatformChoices { get; }

    public IReadOnlyList<string> AccountChoices { get; }

    public IReadOnlyList<IconChoice> Icons => IconGlyphs.Choices;

    public IReadOnlyList<ConnectionProtocol> Protocols { get; } = Enum.GetValues<ConnectionProtocol>();

    public string PlatformName { get; private set; }

    public string Summary => $"{Template.Protocol} · {PlatformName} · {Template.Account ?? "compte au choix"}";

    public string Name
    {
        get => Template.Name;
        set { Template.Name = value; OnPropertyChanged(); }
    }

    public string Icon
    {
        get => string.IsNullOrEmpty(Template.Icon) ? (Template.Protocol == ConnectionProtocol.Ssh ? EntryIcons.Linux : EntryIcons.Windows) : Template.Icon;
        set => Template.Icon = value;
    }

    public FolderChoice? SelectedFolder
    {
        get => Folders.FirstOrDefault(f => f.Id == Template.ParentId) ?? Folders[0];
        set => Template.ParentId = value?.Id;
    }

    public ConnectionProtocol Protocol
    {
        get => Template.Protocol;
        set { Template.Protocol = value; OnPropertyChanged(nameof(Summary)); }
    }

    public PlatformChoice? SelectedPlatform
    {
        get => PlatformChoices.FirstOrDefault(p => p.Id == Template.PlatformId) ?? PlatformChoices[0];
        set
        {
            Template.PlatformId = value?.Id;
            PlatformName = value?.Id is null ? "hérite du dossier" : value.Label;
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

    public string ConnectionComponent
    {
        get => Template.ConnectionComponent;
        set => Template.ConnectionComponent = value;
    }

    public RdpOptions Options => Template.Options;
}
