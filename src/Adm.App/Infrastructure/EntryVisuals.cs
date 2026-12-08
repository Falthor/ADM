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

    /// <summary>Icon kind of the entry (drawn by <see cref="Controls.TypeIcon"/>).</summary>
    public static string Glyph(Entry entry) => EntryIcons.Kind(entry);

    /// <summary>Icon color chosen for the entry (or its type's default), adapted to the theme.</summary>
    public static string IconColor(Entry entry) => ThemeManager.Adapt(EntryIcons.EffectiveColor(entry));

    /// <summary>Icon color of a session entry: red when it cannot open, else its icon color.</summary>
    public static string ConnectionColor(SessionEntry entry, bool valid) =>
        !valid ? (ThemeManager.IsDark ? "#FF99A4" : "#C42B1C") : IconColor(entry);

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
