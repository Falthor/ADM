using Adm.Core;
using Adm.Core.Models;

namespace Adm.App.Infrastructure;

/// <summary>Colors, icons and paths of entries, as drawn in the tree, the tabs and the home page.</summary>
public static class EntryVisuals
{
    /// <summary>Color of the closest folder that has one (raw value, not adapted to the theme); null = none.</summary>
    public static string? FolderColor(Workspace workspace, Guid? folderId) =>
        workspace.Ancestors(folderId).Select(f => f.Color).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c));

    /// <summary>"Production › Windows".</summary>
    public static string Path(Workspace workspace, Guid? folderId) =>
        string.Join(" › ", workspace.Ancestors(folderId).Reverse().Select(f => f.Name));

    public static string Glyph(Entry entry) => IconGlyphs.Glyph(EntryIcons.Effective(entry));

    /// <summary>Icon color: red when incomplete, green for PSM-SSH, teal for direct RDP, accent for PSM-RDP.</summary>
    public static string ConnectionColor(SessionEntry entry, bool valid) =>
        !valid ? (ThemeManager.IsDark ? "#FF99A4" : "#C42B1C")
        : entry switch
        {
            ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => ThemeManager.Adapt("#107C10"),
            RdpEntry => ThemeManager.Adapt("#038387"),
            _ => ThemeManager.Adapt(null),
        };

    /// <summary>"corp.local" for "srv-ad01.corp.local"; empty for a short name or an IP address.</summary>
    public static string Domain(string? address)
    {
        if (string.IsNullOrWhiteSpace(address) || System.Net.IPAddress.TryParse(address, out _))
        {
            return string.Empty;
        }

        var dot = address.IndexOf('.');
        return dot > 0 && dot < address.Length - 1 && !address.Contains('$') ? address[(dot + 1)..] : string.Empty;
    }
}
