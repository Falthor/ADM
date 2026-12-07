using System.Text.RegularExpressions;
using Adm.Core.Models;

namespace Adm.Core;

/// <summary>The user's data plus the IT configuration, with inheritance and variable resolution.</summary>
public sealed partial class Workspace
{
    public Workspace(DataFile data, ItConfig itConfig, string userName)
    {
        Data = data;
        ItConfig = itConfig;
        UserName = userName;
    }

    public DataFile Data { get; }

    public ItConfig ItConfig { get; }

    /// <summary>Value of the built-in $USER$ variable.</summary>
    public string UserName { get; set; }

    public IReadOnlyList<Platform> Platforms => ItConfig.Platforms;

    public IEnumerable<FolderEntry> Folders => Data.Entries.OfType<FolderEntry>();

    public Entry? Find(Guid? id) => id is null ? null : Data.Entries.FirstOrDefault(e => e.Id == id);

    public Platform? FindPlatform(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : Platforms.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<Entry> Children(Guid? parentId) =>
        Data.Entries.Where(e => e.ParentId == parentId);

    /// <summary>Folders from the closest to the root. Guards against cycles.</summary>
    public IEnumerable<FolderEntry> Ancestors(Guid? parentId)
    {
        var seen = new HashSet<Guid>();
        for (var folder = Find(parentId) as FolderEntry; folder is not null && seen.Add(folder.Id); folder = Find(folder.ParentId) as FolderEntry)
        {
            yield return folder;
        }
    }

    public string FolderPath(Guid? folderId) =>
        string.Join("\\", Ancestors(folderId).Reverse().Select(f => f.Name));

    /// <summary>Platform the folder chain gives, and the folder that sets it.</summary>
    public (Platform? Platform, FolderEntry? From) InheritedPlatform(Guid? parentId)
    {
        foreach (var folder in Ancestors(parentId))
        {
            if (!string.IsNullOrWhiteSpace(folder.PlatformId))
            {
                return (FindPlatform(folder.PlatformId), folder);
            }
        }

        return (null, null);
    }

    public Platform? EffectivePlatform(ConnectionEntry entry) =>
        entry.PlatformId is not null ? FindPlatform(entry.PlatformId) : InheritedPlatform(entry.ParentId).Platform;

    /// <summary>Text shown as the origin of variables defined in the settings.</summary>
    public const string SettingsOrigin = "Paramètres";

    /// <summary>Variables visible from a folder: the closest folder wins, then the user's variables, then built-ins.</summary>
    public IReadOnlyList<VariableValue> VisibleVariables(Guid? parentId)
    {
        var result = new Dictionary<string, VariableValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in Ancestors(parentId))
        {
            foreach (var (name, value) in folder.Variables)
            {
                result.TryAdd(name, new VariableValue(name, value, folder.Name));
            }
        }

        foreach (var variable in Data.Variables.Where(v => !string.IsNullOrWhiteSpace(v.Name)))
        {
            result.TryAdd(variable.Name, new VariableValue(variable.Name, variable.Value, SettingsOrigin));
        }

        result.TryAdd("USER", new VariableValue("USER", UserName, "Automatique (compte PSM)"));
        return result.Values.OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Replaces $NAME$ by its value. Unknown names are listed in <paramref name="missing"/>.</summary>
    public string Expand(string text, Guid? parentId, out IReadOnlyList<string> missing)
    {
        var variables = VisibleVariables(parentId).ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var expanded = VariablePattern().Replace(text ?? string.Empty, match =>
        {
            var name = match.Groups[1].Value;
            if (variables.TryGetValue(name, out var value))
            {
                return value;
            }

            unknown.Add(name);
            return match.Value;
        });

        missing = unknown;
        return expanded;
    }

    /// <summary>Everything needed to open the connection, or the reason it cannot open.</summary>
    public ResolvedConnection Resolve(ConnectionEntry entry)
    {
        var problems = new List<string>();
        var platform = EffectivePlatform(entry);
        if (platform is null)
        {
            problems.Add(entry.PlatformId is null
                ? "Aucune plateforme CyberArk : choisis-en une sur l'entrée ou sur un dossier parent."
                : $"La plateforme « {entry.PlatformId} » n'existe plus dans la configuration IT.");
        }

        var account = Expand(entry.Account, entry.ParentId, out var missingAccount);
        var address = Expand(entry.TargetAddress, entry.ParentId, out var missingAddress);
        foreach (var name in missingAccount.Concat(missingAddress).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            problems.Add($"Variable ${name}$ non définie (Paramètres > Variables ou dossiers parents).");
        }

        if (string.IsNullOrWhiteSpace(account))
        {
            problems.Add("Le compte de support est vide.");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            problems.Add("Le FQDN du serveur cible est vide.");
        }

        return new ResolvedConnection(entry, platform, account, address, problems);
    }

    /// <summary>True when <paramref name="folderId"/> is <paramref name="entry"/> itself or below it (moving there would loop).</summary>
    public bool IsSelfOrDescendant(Guid folderId, Entry entry) =>
        folderId == entry.Id || Ancestors(folderId).Any(f => f.Id == entry.Id);

    /// <summary>Removes the entry and, for a folder, everything below it.</summary>
    public int Remove(Entry entry)
    {
        var ids = new HashSet<Guid> { entry.Id };
        bool added;
        do
        {
            added = false;
            foreach (var e in Data.Entries.Where(e => e.ParentId is { } p && ids.Contains(p)))
            {
                added |= ids.Add(e.Id);
            }
        }
        while (added);

        return Data.Entries.RemoveAll(e => ids.Contains(e.Id));
    }

    [GeneratedRegex(@"\$([A-Za-z0-9_]+)\$")]
    private static partial Regex VariablePattern();
}

public sealed record VariableValue(string Name, string Value, string DefinedIn)
{

    public string Token => $"${Name}$";
}

public sealed record ResolvedConnection(
    ConnectionEntry Entry,
    Platform? Platform,
    string Account,
    string TargetAddress,
    IReadOnlyList<string> Problems)
{
    public bool IsValid => Problems.Count == 0;
}
