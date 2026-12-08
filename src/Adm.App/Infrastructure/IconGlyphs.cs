using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.Infrastructure;

/// <summary>Maps <see cref="EntryIcons"/> keys to Segoe MDL2 Assets glyphs (present on every Windows Server).</summary>
public static class IconGlyphs
{
    private static readonly Dictionary<string, string> Glyphs = new(StringComparer.OrdinalIgnoreCase)
    {
        [EntryIcons.Folder] = "",
        [EntryIcons.Windows] = "",
        [EntryIcons.Linux] = "",
        [EntryIcons.Database] = "",
        [EntryIcons.Web] = "",
        [EntryIcons.Shield] = "",
        [EntryIcons.Network] = "",
        [EntryIcons.Storage] = "",
        [EntryIcons.Cloud] = "",
        [EntryIcons.Star] = "",
    };

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        [EntryIcons.Folder] = Loc.T("Icon_Folder"),
        [EntryIcons.Windows] = Loc.T("Icon_Windows"),
        [EntryIcons.Linux] = Loc.T("Icon_Linux"),
        [EntryIcons.Database] = Loc.T("Icon_Database"),
        [EntryIcons.Web] = Loc.T("Icon_Web"),
        [EntryIcons.Shield] = Loc.T("Icon_Shield"),
        [EntryIcons.Network] = Loc.T("Icon_Network"),
        [EntryIcons.Storage] = Loc.T("Icon_Storage"),
        [EntryIcons.Cloud] = Loc.T("Icon_Cloud"),
        [EntryIcons.Star] = Loc.T("Icon_Star"),
    };

    public static string Glyph(string key) => Glyphs.TryGetValue(key, out var g) ? g : Glyphs[EntryIcons.Windows];

    public static IReadOnlyList<IconChoice> Choices { get; } =
        EntryIcons.All.Select(k => new IconChoice(k, Glyph(k), Labels[k])).ToList();

    /// <summary>Colors offered for folders.</summary>
    public static IReadOnlyList<string> FolderColors { get; } =
        new[] { "#0F6CBD", "#2B88D8", "#107C10", "#B26A00", "#8764B8", "#C50F1F", "#616161" };
}

public sealed record IconChoice(string Key, string Glyph, string Label);
