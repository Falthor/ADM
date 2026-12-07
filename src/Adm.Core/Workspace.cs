using System.Text.RegularExpressions;
using Adm.Core.Models;

namespace Adm.Core;

/// <summary>The user's data plus the IT configuration, with platform inheritance and variable resolution.</summary>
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

    /// <summary>RDP settings the folder chain gives, and the folder that sets them (null = application defaults).</summary>
    public (RdpOptions Options, FolderEntry? From) InheritedOptions(Guid? parentId)
    {
        foreach (var folder in Ancestors(parentId))
        {
            if (folder.DefaultRdpOptions is not null)
            {
                return (folder.DefaultRdpOptions, folder);
            }
        }

        return (new RdpOptions(), null);
    }

    public RdpOptions EffectiveOptions(ConnectionEntry entry) => entry.Options ?? InheritedOptions(entry.ParentId).Options;

    /// <summary>The user's variables (Paramètres &gt; Variables) sorted by name, then the built-in $USER$.</summary>
    public IReadOnlyList<VariableValue> Variables =>
        Data.Variables
            .Where(v => !string.IsNullOrWhiteSpace(v.Name) && !IsBuiltInName(v.Name))
            .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new VariableValue(g.First().Name, g.First().Value))
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Append(new VariableValue("USER", UserName))
            .ToList();

    /// <summary>French label of each folder type.</summary>
    public static string TypeLabel(FolderType type) => type switch
    {
        FolderType.Domain => "Domaine",
        FolderType.Site => "Site",
        FolderType.Company => "Société",
        FolderType.Customer => "Client",
        _ => "Dossier",
    };

    /// <summary>
    /// Every variable an entry can use, by category, like RDM's variable list. Values are the
    /// ones seen from <paramref name="parentId"/>; pass null for a list without folder context.
    /// </summary>
    public IReadOnlyList<VariableInfo> Catalog(Guid? parentId, bool withFolderContext = true)
    {
        string? Value(string name) => withFolderContext ? BuiltInValue(name, parentId) : null;
        var list = new List<VariableInfo>();
        foreach (var variable in Variables.Where(v => v.Name != "USER"))
        {
            list.Add(new VariableInfo("Mes variables (Paramètres)", variable.Name, variable.Value, "Créée dans Paramètres > Variables"));
        }

        list.Add(new VariableInfo("Système", "USER", UserName, "Ton login PSM"));
        list.Add(new VariableInfo("Dossier", "PARENT_NAME", Value("PARENT_NAME"), "Nom du dossier qui contient l'entrée"));
        var ancestors = withFolderContext ? Ancestors(parentId).ToList() : new List<FolderEntry>();
        for (var i = 1; i <= FolderEntry.CustomFieldCount; i++)
        {
            var title = ancestors.Select(f => f.CustomFields[i - 1]).FirstOrDefault(f => !string.IsNullOrEmpty(f.Value))?.Title;
            list.Add(new VariableInfo("Champs personnalisés", $"CUSTOM_FIELD{i}", Value($"CUSTOM_FIELD{i}"),
                $"Champ {i} du dossier le plus proche qui le renseigne" + (string.IsNullOrWhiteSpace(title) ? string.Empty : $" ({title})")));
        }

        foreach (var type in Enum.GetValues<FolderType>())
        {
            var prefix = Prefix(type);
            var category = $"Dossier de type {TypeLabel(type)}";
            list.Add(new VariableInfo(category, $"{prefix}_NAME", Value($"{prefix}_NAME"), $"Nom du dossier de type {TypeLabel(type)} le plus proche"));
            for (var i = 1; i <= FolderEntry.CustomFieldCount; i++)
            {
                list.Add(new VariableInfo(category, $"{prefix}_CUSTOM_FIELD{i}", Value($"{prefix}_CUSTOM_FIELD{i}"), $"Champ {i} de ce dossier"));
            }
        }

        return list;
    }

    /// <summary>Variable prefix of each folder type, as in RDM ($DOMAIN_NAME$, $SITE_CUSTOM_FIELD1$…).</summary>
    public static string Prefix(FolderType type) => type.ToString().ToUpperInvariant();

    /// <summary>True for names ADM computes itself, which a user variable cannot take.</summary>
    public static bool IsBuiltInName(string name) => BuiltInPattern().IsMatch(name);

    /// <summary>Value of a computed variable seen from <paramref name="parentId"/>, or null if it gives nothing.</summary>
    public string? BuiltInValue(string name, Guid? parentId)
    {
        var upper = name.ToUpperInvariant();
        if (upper == "USER")
        {
            return UserName;
        }

        var ancestors = Ancestors(parentId).ToList();
        if (upper == "PARENT_NAME")
        {
            return ancestors.FirstOrDefault()?.Name;
        }

        var match = BuiltInPattern().Match(upper);
        if (!match.Success)
        {
            return null;
        }

        var prefix = match.Groups["type"].Value;
        var candidates = prefix.Length == 0
            ? ancestors
            : ancestors.Where(f => Prefix(f.FolderType) == prefix).Take(1).ToList();
        if (match.Groups["field"].Success)
        {
            var index = int.Parse(match.Groups["field"].Value) - 1;
            return candidates.Select(f => f.CustomFields[index].Value).FirstOrDefault(v => !string.IsNullOrEmpty(v));
        }

        return candidates.FirstOrDefault()?.Name;
    }

    /// <summary>
    /// Replaces $NAME$ by its value: computed variables first ($USER$, $PARENT_NAME$, $DOMAIN_NAME$,
    /// $CUSTOM_FIELD1$…, from the folders above <paramref name="parentId"/>), then the user's variables.
    /// Unknown or empty names are listed in <paramref name="missing"/>.
    /// </summary>
    public string Expand(string text, Guid? parentId, out IReadOnlyList<string> missing)
    {
        var variables = Variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var expanded = VariablePattern().Replace(text ?? string.Empty, match =>
        {
            var name = match.Groups[1].Value;
            var value = IsBuiltInName(name) ? BuiltInValue(name, parentId) : variables.GetValueOrDefault(name);
            if (value is not null)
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
            problems.Add(IsBuiltInName(name)
                ? $"Variable ${name}$ vide : aucun dossier parent ne la renseigne."
                : $"Variable ${name}$ non définie dans Paramètres > Variables.");
        }

        if (string.IsNullOrWhiteSpace(account))
        {
            problems.Add("Le compte de support est vide.");
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            problems.Add("Le FQDN du serveur cible est vide.");
        }

        return new ResolvedConnection(entry, platform, account, address, EffectiveOptions(entry).Clone(), problems);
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

    [GeneratedRegex(@"^(USER|PARENT_NAME|(?:(?<type>FOLDER|DOMAIN|SITE|COMPANY|CUSTOMER)_)?CUSTOM_FIELD(?<field>[1-5])|(?<type>FOLDER|DOMAIN|SITE|COMPANY|CUSTOMER)_NAME)$", RegexOptions.IgnoreCase)]
    private static partial Regex BuiltInPattern();
}

public sealed record VariableValue(string Name, string Value)
{

    public string Token => $"${Name}$";
}

/// <summary>One line of the variable list: its value is null when nothing gives one here.</summary>
public sealed record VariableInfo(string Category, string Name, string? Value, string Description)
{
    public string Token => $"${Name}$";
}

public sealed record ResolvedConnection(
    ConnectionEntry Entry,
    Platform? Platform,
    string Account,
    string TargetAddress,
    RdpOptions Options,
    IReadOnlyList<string> Problems)
{
    public bool IsValid => Problems.Count == 0;
}
