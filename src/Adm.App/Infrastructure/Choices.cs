using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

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
        new(FolderType.Folder, Workspace.TypeLabel(FolderType.Folder)),
        new(FolderType.Domain, Workspace.TypeLabel(FolderType.Domain)),
        new(FolderType.VSphere, Workspace.TypeLabel(FolderType.VSphere)),
        new(FolderType.Site, Workspace.TypeLabel(FolderType.Site)),
        new(FolderType.Company, Workspace.TypeLabel(FolderType.Company)),
        new(FolderType.Application, Workspace.TypeLabel(FolderType.Application)),
    };
}

public static class ChoiceLists
{
    public static List<FolderChoice> Folders(Workspace workspace, Entry? exclude = null)
    {
        var list = new List<FolderChoice> { new(null, Loc.T("Common_Root")) };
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
            ? Loc.F("Platform_InheritedFrom", from.Name, platform.Name)
            : Loc.T("Platform_InheritedNone");
        return new[] { new PlatformChoice(null, inherit) }
            .Concat(workspace.ItConfig.WindowsPlatforms.Select(p => new PlatformChoice(p.Id, p.DisplayName)))
            .ToList();
    }

    /// <summary>RDP settings the folders above give, with the name of their source.</summary>
    public static (RdpOptions Options, string Source) InheritedRdp(Workspace workspace, Guid? parentId)
    {
        var (options, from) = workspace.InheritedOptions(parentId);
        return (options, from is null ? Loc.T("Rdp_SourceDefaults") : Loc.F("Rdp_SourceFolder", from.Name));
    }

    /// <summary>Platforms for a folder: the first choice removes the folder's own platform ("Aucune : hériter de …").</summary>
    public static List<PlatformChoice> ForFolder(Workspace workspace, Guid? parentId)
    {
        var (platform, from) = workspace.InheritedPlatform(parentId);
        var none = platform is not null && from is not null
            ? Loc.F("Folder_PlatformNoneInherit", from.Name, platform.Name)
            : Loc.T("Folder_PlatformNone");
        return new[] { new PlatformChoice(null, none) }
            .Concat(workspace.ItConfig.WindowsPlatforms.Select(p => new PlatformChoice(p.Id, p.DisplayName)))
            .ToList();
    }

    public static List<PlatformChoice> ForTemplate(Workspace workspace) =>
        new[] { new PlatformChoice(null, Loc.T("Platform_InheritFolder")) }
            .Concat(workspace.ItConfig.WindowsPlatforms.Select(p => new PlatformChoice(p.Id, p.DisplayName)))
            .ToList();
}
