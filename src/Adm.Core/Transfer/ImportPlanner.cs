using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.Core.Transfer;

/// <summary>Choices made in the preview.</summary>
public sealed class ImportOptions
{
    /// <summary>Folder that receives the import; null = root.</summary>
    public Guid? DestinationId { get; set; }

    public DuplicateMode Duplicates { get; set; } = DuplicateMode.Ignore;

    /// <summary>ADM platform chosen for each PSM server of the file (key → platform id, null = none).</summary>
    public Dictionary<string, string?> ServerPlatforms { get; } = new();

    /// <summary>Values typed for the variables the entries use (may be empty: the variable is still created).</summary>
    public Dictionary<string, string> VariableValues { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Lines the user unticked (ids of the package items).</summary>
    public HashSet<Guid> Excluded { get; } = new();

    /// <summary>Export password, for an ADM export whose passwords are protected.</summary>
    public string? ExportPassword { get; set; }

    /// <summary>Encrypts a password for this Windows user (DPAPI).</summary>
    public Func<string, string>? ProtectPassword { get; set; }
}

public sealed record ImportResult(int Added, int Replaced, int Skipped, int VariablesAdded, IReadOnlyList<string> EmptyVariables, Guid? FirstId);

/// <summary>Turns a package into entries of the user's file: folders merged by name, duplicates handled, platforms mapped.</summary>
public static class ImportPlanner
{
    /// <summary>The ADM platform that matches a PSM server of the file: same id, name or PSM host (or same short host name).</summary>
    public static string? MatchPlatform(PsmServerRef server, IReadOnlyList<Platform> platforms)
    {
        static string Short(string host) => host.Split('.')[0];
        var id = server.Key.StartsWith("platform:", StringComparison.Ordinal) ? server.Key["platform:".Length..] : null;
        return platforms.FirstOrDefault(p => id is not null && string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))?.Id
            ?? platforms.FirstOrDefault(p => server.Host.Length > 0 && string.Equals(p.PsmHost, server.Host, StringComparison.OrdinalIgnoreCase))?.Id
            ?? platforms.FirstOrDefault(p => string.Equals(p.Name, server.Name, StringComparison.OrdinalIgnoreCase) || string.Equals(p.Id, server.Name, StringComparison.OrdinalIgnoreCase))?.Id
            ?? platforms.FirstOrDefault(p => server.Host.Length > 0 && p.PsmHost.Length > 0 && string.Equals(Short(p.PsmHost), Short(server.Host), StringComparison.OrdinalIgnoreCase))?.Id;
    }

    /// <summary>State of each line for the preview.</summary>
    public static Dictionary<Guid, ImportState> Preview(DataFile data, ImportPackage package, ImportOptions options, IReadOnlyList<Platform> platforms)
    {
        var plan = Plan(data, package, options.DestinationId);
        var states = new Dictionary<Guid, ImportState>();
        foreach (var item in package.Items)
        {
            states[item.Entry.Id] = !item.IsSupported ? ImportState.Unsupported
                : plan.ContainsKey(item.Entry.Id) && !item.IsFolder ? ImportState.Exists
                : item.Entry is ConnectionEntry && PlatformFor(item, options, platforms) is null && HasServer(item) ? ImportState.UnknownPlatform
                : ImportState.New;
        }

        return states;
    }

    /// <summary>Variables the importable lines use that the user does not have yet, or has empty.</summary>
    public static IReadOnlyList<string> VariablesToFill(DataFile data, ImportPackage package) =>
        VariableScanner.UserVariables(package.Items.Where(i => i.IsSupported).Select(i => i.Entry))
            .Where(name => !data.Variables.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase) && v.Value.Length > 0))
            .ToList();

    public static ImportResult Apply(DataFile data, ImportPackage package, ImportOptions options, IReadOnlyList<Platform> platforms)
    {
        var plan = Plan(data, package, options.DestinationId);
        var key = package.Protection is { } protection && !string.IsNullOrEmpty(options.ExportPassword) ? protection.Open(options.ExportPassword) : null;
        var map = new Dictionary<Guid, Guid>();
        int added = 0, replaced = 0, skipped = 0;
        Guid? first = null;
        var needed = NeededFolders(package, options);

        foreach (var item in package.Items)
        {
            var source = item.Entry;
            var parent = source.ParentId is { } p && map.TryGetValue(p, out var mapped) ? mapped : options.DestinationId;
            if (source is FolderEntry)
            {
                if (!needed.Contains(source.Id))
                {
                    continue;
                }

                if (plan.TryGetValue(source.Id, out var existingFolder))
                {
                    map[source.Id] = existingFolder.Id;
                    continue;
                }
            }
            else if (!item.IsSupported || options.Excluded.Contains(source.Id))
            {
                skipped++;
                continue;
            }

            var copy = EntryCloner.Clone(source);
            copy.Id = Guid.NewGuid();
            copy.ParentId = parent;
            SetPlatform(copy, item, options, platforms);
            foreach (var credentials in AdmJsonFormat.CredentialsOf(copy))
            {
                credentials.ProtectedPassword = OpenPassword(credentials.ProtectedPassword, key, options.ProtectPassword);
            }

            if (copy is not FolderEntry && plan.TryGetValue(source.Id, out var existing))
            {
                switch (options.Duplicates)
                {
                    case DuplicateMode.Ignore:
                        skipped++;
                        continue;
                    case DuplicateMode.Replace:
                        copy.Id = existing.Id;
                        copy.ParentId = existing.ParentId;
                        copy.IsFavorite = existing.IsFavorite;
                        data.Entries[data.Entries.IndexOf(existing)] = copy;
                        map[source.Id] = copy.Id;
                        replaced++;
                        first ??= copy.Id;
                        continue;
                    default:
                        copy.Name = Loc.F("Import_CopyName", copy.Name);
                        break;
                }
            }

            data.Entries.Add(copy);
            map[source.Id] = copy.Id;
            first ??= copy.Id;
            if (copy is not FolderEntry)
            {
                added++;
            }
        }

        var variablesAdded = 0;
        foreach (var (name, value) in options.VariableValues)
        {
            var existing = data.Variables.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                data.Variables.Add(new UserVariable { Name = name, Value = value ?? string.Empty });
                variablesAdded++;
            }
            else if (existing.Value.Length == 0 && !string.IsNullOrEmpty(value))
            {
                existing.Value = value;
            }
        }

        var empty = options.VariableValues.Keys
            .Where(name => data.Variables.Any(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase) && v.Value.Length == 0))
            .ToList();
        return new ImportResult(added, replaced, skipped, variablesAdded, empty, first);
    }

    private static bool HasServer(ImportItem item) => item.PsmServerKey is not null;

    private static string? PlatformFor(ImportItem item, ImportOptions options, IReadOnlyList<Platform> platforms) =>
        item.PsmServerKey is { } key && options.ServerPlatforms.TryGetValue(key, out var id) && platforms.Any(p => p.Id == id) ? id : null;

    private static void SetPlatform(Entry copy, ImportItem item, ImportOptions options, IReadOnlyList<Platform> platforms)
    {
        var platform = PlatformFor(item, options, platforms);
        switch (copy)
        {
            case ConnectionEntry connection when item.PsmServerKey is not null:
                connection.PlatformId = platform;
                break;
            case FolderEntry folder when item.PsmServerKey is not null:
                folder.PlatformId = platform;
                break;
        }
    }

    /// <summary>Password protected by the export password → DPAPI for this user; empty when it cannot be opened.</summary>
    private static string OpenPassword(string value, byte[]? key, Func<string, string>? protect)
    {
        if (string.IsNullOrEmpty(value) || key is null || protect is null)
        {
            return string.Empty;
        }

        return ExportProtection.Decrypt(value, key) is { Length: > 0 } plain ? protect(plain) : string.Empty;
    }

    /// <summary>Folders to create or reuse: ticked ones, and any holding a ticked entry.</summary>
    private static HashSet<Guid> NeededFolders(ImportPackage package, ImportOptions options)
    {
        var needed = new HashSet<Guid>();
        foreach (var item in package.Items.Where(i => !options.Excluded.Contains(i.Entry.Id) && (i.IsFolder || i.IsSupported)))
        {
            for (Guid? id = item.Entry.Id; id is { } current && package.Find(current) is { } node; id = node.Entry.ParentId)
            {
                if (node.IsFolder)
                {
                    needed.Add(current);
                }
            }
        }

        return needed;
    }

    /// <summary>For each line, the entry of the file it falls on: same folder name at the same place, or same name and type in the same folder.</summary>
    private static Dictionary<Guid, Entry> Plan(DataFile data, ImportPackage package, Guid? destinationId)
    {
        var existing = new Dictionary<Guid, Entry>();
        foreach (var item in package.Items)
        {
            var source = item.Entry;
            Guid? parent = source.ParentId is { } p
                ? existing.TryGetValue(p, out var folder) ? folder.Id : (Guid?)Guid.Empty
                : destinationId;
            if (parent == Guid.Empty)
            {
                // The folder above is new: nothing below it can exist yet.
                continue;
            }

            var match = data.Entries.FirstOrDefault(e =>
                e.ParentId == parent
                && e.GetType() == source.GetType()
                && string.Equals(e.Name, source.Name, StringComparison.CurrentCultureIgnoreCase));
            if (match is not null)
            {
                existing[source.Id] = match;
            }
        }

        return existing;
    }
}
