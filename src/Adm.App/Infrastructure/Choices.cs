using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Infrastructure;

/// <summary>Item for platform combo boxes; a null id means "inherit" / "none".</summary>
public sealed record PlatformChoice(string? Id, string Label);

/// <summary>Item for folder combo boxes; a null id means the root.</summary>
public sealed record FolderChoice(Guid? Id, string Label);

/// <summary>Folder type with its French label.</summary>
public sealed record FolderTypeChoice(FolderType Type, string Label)
{
    public static IReadOnlyList<FolderTypeChoice> All { get; } = new FolderTypeChoice[]
    {
        new(FolderType.Folder, "Dossier"),
        new(FolderType.Domain, "Domaine"),
        new(FolderType.Site, "Site"),
        new(FolderType.Company, "Société"),
        new(FolderType.Customer, "Client"),
    };
}

public static class ChoiceLists
{
    public static List<FolderChoice> Folders(Workspace workspace, Entry? exclude = null)
    {
        var list = new List<FolderChoice> { new(null, "(racine)") };
        list.AddRange(workspace.Folders
            .Where(f => exclude is null || !workspace.IsSelfOrDescendant(f.Id, exclude))
            .Select(f => new FolderChoice(f.Id, workspace.FolderPath(f.Id)))
            .OrderBy(f => f.Label, StringComparer.CurrentCultureIgnoreCase));
        return list;
    }

    /// <summary>Platforms for a connection: first item inherits from the folder chain.</summary>
    public static List<PlatformChoice> ForConnection(Workspace workspace, Guid? parentId)
    {
        var (platform, from) = workspace.InheritedPlatform(parentId);
        var inherit = platform is not null && from is not null
            ? $"Hérité de {from.Name} : {platform.Name}"
            : "Hérité du dossier : aucune plateforme définie";
        return new[] { new PlatformChoice(null, inherit) }
            .Concat(workspace.Platforms.Select(p => new PlatformChoice(p.Id, p.Name)))
            .ToList();
    }

    /// <summary>RDP settings the folders above give, with the name of their source.</summary>
    public static (RdpOptions Options, string Source) InheritedRdp(Workspace workspace, Guid? parentId)
    {
        var (options, from) = workspace.InheritedOptions(parentId);
        return (options, from is null ? "valeurs par défaut d'ADM" : $"dossier {from.Name}");
    }

    public static List<PlatformChoice> ForFolder(Workspace workspace) =>
        new[] { new PlatformChoice(null, "Aucune") }
            .Concat(workspace.Platforms.Select(p => new PlatformChoice(p.Id, p.Name)))
            .ToList();

    public static List<PlatformChoice> ForTemplate(Workspace workspace) =>
        new[] { new PlatformChoice(null, "Hériter du dossier") }
            .Concat(workspace.Platforms.Select(p => new PlatformChoice(p.Id, p.Name)))
            .ToList();
}
