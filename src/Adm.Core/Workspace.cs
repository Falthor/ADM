using System.Text.RegularExpressions;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.Core;

/// <summary>The user's data plus the IT configuration, with platform inheritance and variable resolution.</summary>
public sealed partial class Workspace
{
    public Workspace(DataFile data, ItConfig itConfig, string userName)
    {
        Data = data;
        ItConfig = itConfig.Normalize();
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

    /// <summary>
    /// Account the folder chain gives to entries that leave theirs empty: the support account for
    /// PSM-RDP, "compte # adresse" for PSM-SSH, the "Compte vSphere" of a vSphere folder (never the
    /// support account of another folder) for vSphere. Empty when no folder sets one.
    /// </summary>
    public (string Account, FolderEntry? From) InheritedAccount(Guid? parentId, ConnectionProtocol protocol)
    {
        foreach (var folder in Ancestors(parentId))
        {
            var value = protocol switch
            {
                ConnectionProtocol.Ssh => folder.SshAccount,
                ConnectionProtocol.VSphere => folder.FolderType == FolderType.VSphere ? folder.VSphereAccount : string.Empty,
                _ => folder.FolderType == FolderType.VSphere ? string.Empty : folder.SupportAccount,
            };
            if (!string.IsNullOrWhiteSpace(value))
            {
                return (value.Trim(), folder);
            }
        }

        return (string.Empty, null);
    }

    /// <summary>
    /// Platform the entry connects through: Linux entries always use the PSMP of the IT list (no
    /// platform of their own); Windows and vSphere entries their own platform, else their folder's.
    /// </summary>
    public Platform? EffectivePlatform(ConnectionEntry entry) =>
        entry.Protocol == ConnectionProtocol.Ssh ? ItConfig.PsmpPlatform
        : entry.PlatformId is not null ? FindPlatform(entry.PlatformId) : InheritedPlatform(entry.ParentId).Platform;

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

    public RdpOptions EffectiveOptions(SessionEntry entry) => entry.Options ?? InheritedOptions(entry.ParentId).Options;

    /// <summary>The user's variables (Paramètres &gt; Variables) sorted by name, then the built-in $USER$.</summary>
    public IReadOnlyList<VariableValue> Variables =>
        Data.Variables
            .Where(v => !string.IsNullOrWhiteSpace(v.Name) && !IsBuiltInName(v.Name))
            .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new VariableValue(g.First().Name, g.First().Value, g.First().System))
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Append(new VariableValue("USER", UserName))
            .ToList();

    /// <summary>Text color of the entry's name; null = ADM's automatic colors.</summary>
    public string? EffectiveTextColor(Entry entry) => EffectiveColor(entry, e => (e.TextColorMode, e.TextColor));

    /// <summary>Color of the entry's session tab and frame; null = none.</summary>
    public string? EffectiveTabColor(Entry entry) => EffectiveColor(entry, e => (e.TabColorMode, e.TabColor));

    /// <summary>Custom = its color, Automatic = null, Inherited = the folder just above (root: null).</summary>
    private string? EffectiveColor(Entry entry, Func<Entry, (ColorMode Mode, string Color)> setting)
    {
        Entry? current = entry;
        for (var depth = 0; current is not null && depth < 64; depth++)
        {
            var (mode, color) = setting(current);
            switch (mode)
            {
                case ColorMode.Custom:
                    return IsColor(color) ? color.Trim() : null;
                case ColorMode.Automatic:
                    return null;
            }

            current = current.ParentId is { } parent ? Find(parent) as FolderEntry : null;
        }

        return null;
    }

    /// <summary>"#RRGGBB".</summary>
    public static bool IsColor(string? color) =>
        color is not null && System.Text.RegularExpressions.Regex.IsMatch(color.Trim(), "^#[0-9A-Fa-f]{6}$");

    /// <summary>The user's variables of one system, for the account fields (Windows support account, Linux "compte#adresse").</summary>
    public IReadOnlyList<VariableValue> AccountVariables(VariableSystem system) =>
        Variables.Where(v => v.Name != "USER" && v.System == system).ToList();

    /// <summary>French label of each folder type.</summary>
    public static string TypeLabel(FolderType type) => type switch
    {
        FolderType.Domain => Loc.T("FolderType_Domain"),
        FolderType.Site => Loc.T("FolderType_Site"),
        FolderType.Company => Loc.T("FolderType_Company"),
        FolderType.Application => Loc.T("FolderType_Application"),
        FolderType.VSphere => Loc.T("FolderType_VSphere"),
        _ => Loc.T("FolderType_Folder"),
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
            list.Add(new VariableInfo(Loc.T("Catalog_Mine"), variable.Name, variable.Value, Loc.T("Catalog_MineDescription")));
        }

        list.Add(new VariableInfo(Loc.T("Catalog_System"), "USER", UserName, Loc.T("Catalog_User")));
        list.Add(new VariableInfo(Loc.T("Catalog_System"), "NAME", null, Loc.T("Catalog_EntryName")));
        list.Add(new VariableInfo(Loc.T("Catalog_Folder"), "PARENT_NAME", Value("PARENT_NAME"), Loc.T("Catalog_ParentName")));
        var ancestors = withFolderContext ? Ancestors(parentId).ToList() : new List<FolderEntry>();
        for (var i = 1; i <= FolderEntry.CustomFieldCount; i++)
        {
            var title = ancestors.Select(f => f.CustomFields[i - 1]).FirstOrDefault(f => !string.IsNullOrEmpty(f.Value))?.Title;
            list.Add(new VariableInfo(Loc.T("Catalog_CustomFields"), $"CUSTOM_FIELD{i}", Value($"CUSTOM_FIELD{i}"),
                Loc.F("Catalog_CustomField", i) + (string.IsNullOrWhiteSpace(title) ? string.Empty : $" ({title})")));
        }

        foreach (var type in Enum.GetValues<FolderType>())
        {
            var prefix = Prefix(type);
            var category = Loc.F("Catalog_TypedFolder", TypeLabel(type));
            list.Add(new VariableInfo(category, $"{prefix}_NAME", Value($"{prefix}_NAME"), Loc.F("Catalog_TypedName", TypeLabel(type))));
            for (var i = 1; i <= FolderEntry.CustomFieldCount; i++)
            {
                list.Add(new VariableInfo(category, $"{prefix}_CUSTOM_FIELD{i}", Value($"{prefix}_CUSTOM_FIELD{i}"), Loc.F("Catalog_TypedField", i)));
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
        if (prefix == "CUSTOMER")
        {
            // Earlier name of the Application type (and RDM's): $CUSTOMER_NAME$ keeps working.
            prefix = Prefix(FolderType.Application);
        }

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
    /// <param name="entryName">Name of the entry being resolved, for $NAME$ (as in RDM); null = unknown.</param>
    public string Expand(string text, Guid? parentId, out IReadOnlyList<string> missing, string? entryName = null)
    {
        var variables = Variables.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        var unknown = new List<string>();
        var expanded = VariablePattern().Replace(text ?? string.Empty, match =>
        {
            var name = match.Groups[1].Value;
            var value = string.Equals(name, "NAME", StringComparison.OrdinalIgnoreCase)
                ? entryName
                : IsBuiltInName(name) ? BuiltInValue(name, parentId) : variables.GetValueOrDefault(name);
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
        var codes = new List<string>();
        void Problem(string key, string? detail = null, params object[] args)
        {
            problems.Add(args.Length == 0 ? Loc.T(key) : Loc.F(key, args));
            codes.Add(detail is null ? key : $"{key}({detail})");
        }

        var platform = EffectivePlatform(entry);
        if (entry.Protocol == ConnectionProtocol.Ssh)
        {
            // Linux: only through the PSMP (the lin_ops accounts need the MFA caching key).
            if (platform is null)
            {
                Problem("Problem_NoPsmp");
            }
        }
        else if (platform is null)
        {
            if (entry.PlatformId is null)
            {
                Problem("Problem_NoPlatform");
            }
            else
            {
                Problem("Problem_UnknownPlatform", entry.PlatformId, entry.PlatformId);
            }
        }
        else if (!platform.IsForWindows)
        {
            Problem("Problem_PlatformNotWindows", platform.Id, platform.Name);
            platform = null;
        }
        else if (!platform.Enabled)
        {
            Problem("Problem_PlatformDisabled", platform.Id, platform.Name);
        }

        var accountFrom = (FolderEntry?)null;
        var accountText = entry.Account;
        if (string.IsNullOrWhiteSpace(accountText))
        {
            (accountText, accountFrom) = InheritedAccount(entry.ParentId, entry.Protocol);
        }

        var account = Expand(accountText, entry.ParentId, out var missingAccount, entry.Name);
        var address = Expand(entry.TargetAddress, entry.ParentId, out var missingAddress, entry.Name);
        foreach (var name in missingAccount.Concat(missingAddress).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Problem(IsBuiltInName(name) ? "Problem_EmptyBuiltIn" : "Problem_UnknownVariable", name, name);
        }

        if (string.IsNullOrWhiteSpace(account))
        {
            Problem(entry.Protocol switch
            {
                ConnectionProtocol.Ssh => "Problem_EmptySshAccount",
                ConnectionProtocol.VSphere => "Problem_EmptyVSphereAccount",
                _ => "Problem_EmptyAccount",
            });
        }
        else if (entry.Protocol == ConnectionProtocol.Ssh && !Adm.Core.Ssh.PsmpTarget.IsValidAccount(account))
        {
            Problem("Problem_BadSshAccount", null, account.Trim());
        }

        if (string.IsNullOrWhiteSpace(address))
        {
            Problem("Problem_EmptyFqdn");
        }

        return new ResolvedConnection(entry, platform, account, address, EffectiveOptions(entry).Clone(), problems) { AccountFrom = accountFrom, ProblemCodes = codes };
    }

    /// <summary>Credentials an RDP entry uses, and the folder they come from when inherited.</summary>
    public (CredentialSettings? Credentials, FolderEntry? From) EffectiveCredentials(RdpEntry entry) =>
        entry.Credentials.Mode == CredentialMode.Inherited ? InheritedCredentials(entry.ParentId) : (entry.Credentials, null);

    /// <summary>Closest folder (from <paramref name="parentId"/> up) that sets credentials other than "inherited".</summary>
    public (CredentialSettings? Credentials, FolderEntry? From) InheritedCredentials(Guid? parentId)
    {
        foreach (var folder in Ancestors(parentId))
        {
            if (folder.Credentials is { Mode: not CredentialMode.Inherited } credentials)
            {
                return (credentials, folder);
            }
        }

        return (null, null);
    }

    /// <summary>Everything needed to open a direct RDP entry, or the reason it cannot open.</summary>
    public ResolvedRdp Resolve(RdpEntry entry)
    {
        var problems = new List<string>();
        var codes = new List<string>();
        void Problem(string key, string? detail = null, params object[] args)
        {
            problems.Add(args.Length == 0 ? Loc.T(key) : Loc.F(key, args));
            codes.Add(detail is null ? key : $"{key}({detail})");
        }

        var host = Expand(entry.Host, entry.ParentId, out var missingHost, entry.Name);
        var (credentials, from) = EffectiveCredentials(entry);
        var userName = string.Empty;
        IReadOnlyList<string> missingUser = Array.Empty<string>();
        if (credentials is null)
        {
            Problem("Problem_NoInheritedCredentials");
        }
        else
        {
            switch (credentials.Mode)
            {
                case CredentialMode.LoginPassword:
                    userName = Expand(credentials.UserName, entry.ParentId, out missingUser, entry.Name);
                    if (string.IsNullOrWhiteSpace(userName))
                    {
                        Problem("Problem_EmptyLogin");
                    }

                    break;
                case CredentialMode.KeePass when !credentials.HasKeePassChoice:
                    Problem("Problem_NoKeePassEntry");
                    break;
            }
        }

        foreach (var name in missingHost.Concat(missingUser).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Problem(IsBuiltInName(name) ? "Problem_EmptyBuiltIn" : "Problem_UnknownVariable", name, name);
        }

        if (string.IsNullOrWhiteSpace(host))
        {
            Problem("Problem_EmptyHost");
        }

        return new ResolvedRdp(entry, host, credentials, from, userName, EffectiveOptions(entry).Clone(), problems) { ProblemCodes = codes };
    }

    /// <summary>Address shown for any session entry (target FQDN or RDP host), after variables.</summary>
    public string AddressOf(SessionEntry entry) => entry switch
    {
        ConnectionEntry c => Resolve(c).TargetAddress,
        RdpEntry r => Expand(r.Host, r.ParentId, out _, r.Name),
        _ => string.Empty,
    };

    /// <summary>Problems that prevent opening the entry; empty when it can open.</summary>
    public IReadOnlyList<string> ProblemsOf(SessionEntry entry) => entry switch
    {
        ConnectionEntry c => Resolve(c).Problems,
        RdpEntry r => Resolve(r).Problems,
        _ => Array.Empty<string>(),
    };

    /// <summary>True when <paramref name="folderId"/> is <paramref name="entry"/> itself or below it (moving there would loop).</summary>
    public bool IsSelfOrDescendant(Guid folderId, Entry entry) =>
        folderId == entry.Id || Ancestors(folderId).Any(f => f.Id == entry.Id);

    /// <summary>Everything below <paramref name="folderId"/>, parents before children.</summary>
    public IReadOnlyList<Entry> Descendants(Guid folderId)
    {
        var result = new List<Entry>();
        var queue = new Queue<Guid>();
        queue.Enqueue(folderId);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var child in Data.Entries.Where(e => e.ParentId == id))
            {
                result.Add(child);
                if (child is FolderEntry)
                {
                    queue.Enqueue(child.Id);
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Copies of everything below <paramref name="sourceFolderId"/>, with new ids, placed under
    /// <paramref name="targetFolderId"/> (the copy of the folder). Nothing is added to the workspace.
    /// </summary>
    public List<Entry> CopyContents(Guid sourceFolderId, Guid targetFolderId)
    {
        var ids = new Dictionary<Guid, Guid> { [sourceFolderId] = targetFolderId };
        var copies = new List<Entry>();
        foreach (var entry in Descendants(sourceFolderId))
        {
            var copy = EntryCloner.Clone(entry);
            copy.Id = Guid.NewGuid();
            ids[entry.Id] = copy.Id;
            copy.ParentId = ids[entry.ParentId!.Value];
            copy.IsFavorite = false;

            copies.Add(copy);
        }

        return copies;
    }

    /// <summary>Copy of <paramref name="entry"/> (and, for a folder, of its contents) under <paramref name="parentId"/>; added to the workspace.</summary>
    public Entry Paste(Entry entry, Guid? parentId)
    {
        var copy = EntryCloner.Clone(entry);
        copy.Id = Guid.NewGuid();
        copy.ParentId = parentId;
        copy.IsFavorite = false;
        // Contents are read before the copy is added: pasting a folder into itself copies it once.
        var contents = entry is FolderEntry ? CopyContents(entry.Id, copy.Id) : new List<Entry>();

        if (Data.Entries.Any(e => e.ParentId == parentId && string.Equals(e.Name, copy.Name, StringComparison.OrdinalIgnoreCase)))
        {
            copy.Name = Loc.F("Common_CopyName", entry.Name);
        }

        Data.Entries.Add(copy);
        Data.Entries.AddRange(contents);

        return copy;
    }

    /// <summary>Moves the entry under <paramref name="parentId"/> (null = root); false when a folder would go inside itself.</summary>
    public bool Move(Entry entry, Guid? parentId)
    {
        if (parentId is { } target && IsSelfOrDescendant(target, entry))
        {
            return false;
        }

        entry.ParentId = parentId;
        return true;
    }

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

    [GeneratedRegex(@"^(USER|NAME|PARENT_NAME|(?:(?<type>FOLDER|DOMAIN|SITE|COMPANY|APPLICATION|CUSTOMER|VSPHERE)_)?CUSTOM_FIELD(?<field>[1-5])|(?<type>FOLDER|DOMAIN|SITE|COMPANY|APPLICATION|CUSTOMER|VSPHERE)_NAME)$", RegexOptions.IgnoreCase)]
    private static partial Regex BuiltInPattern();
}

public sealed record VariableValue(string Name, string Value, VariableSystem System = VariableSystem.Windows)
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

    /// <summary>Keys of the problems ("Problem_EmptyFqdn", "Problem_UnknownVariable(SUPPORT)"), for the journal: no account nor server.</summary>
    public IReadOnlyList<string> ProblemCodes { get; init; } = Array.Empty<string>();

    /// <summary>Folder the account comes from when the entry leaves it empty; null = the entry's own.</summary>
    public FolderEntry? AccountFrom { get; init; }

    /// <summary>Linux entry: SSH session in ADM through the PSMP (the only way for Linux servers).</summary>
    public bool UsesPsmp => Entry.Protocol == ConnectionProtocol.Ssh && Platform is { } platform && platform.SshHost.Length > 0;

    /// <summary>"compte#adresse" split: the address part ("012345_P"), empty when there is no "#".</summary>
    public string AccountAddress => Entry.Protocol == ConnectionProtocol.Ssh && Account.IndexOf('#') is var i and >= 0 ? Account[(i + 1)..].Trim() : string.Empty;
}

/// <summary>A direct RDP entry ready to open (the password is read when connecting).</summary>
public sealed record ResolvedRdp(
    RdpEntry Entry,
    string Host,
    CredentialSettings? Credentials,
    FolderEntry? CredentialsFrom,
    string UserName,
    RdpOptions Options,
    IReadOnlyList<string> Problems)
{
    public bool IsValid => Problems.Count == 0;

    /// <summary>Keys of the problems ("Problem_EmptyFqdn", "Problem_UnknownVariable(SUPPORT)"), for the journal: no account nor server.</summary>
    public IReadOnlyList<string> ProblemCodes { get; init; } = Array.Empty<string>();
}
