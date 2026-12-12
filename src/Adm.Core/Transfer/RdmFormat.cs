using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.Core.Transfer;

/// <summary>
/// Remote Desktop Manager export (.rdm): XML list of &lt;Connection&gt;. Read leniently: each user's
/// RDM may write more or fewer fields, in any order. Folders are "Group" connections whose
/// &lt;Group&gt; is their path; entries give their folder path in &lt;Group&gt;.
/// </summary>
public static partial class RdmFormat
{
    public static ImportPackage Read(string xml, string sourceName)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(xml);
        }
        catch (XmlException)
        {
            throw new TransferException(Loc.T("Import_RdmUnreadable"));
        }

        var connections = document.Descendants().Where(e => Is(e, "Connection") && !e.Ancestors().Any(a => Is(a, "Connection"))).ToList();
        if (connections.Count == 0)
        {
            throw new TransferException(Loc.T("Import_RdmEmpty"));
        }

        var package = new ImportPackage { Format = TransferFormat.Rdm, SourceName = sourceName };
        var folders = new Dictionary<string, ImportItem>(StringComparer.OrdinalIgnoreCase);

        // Folders first, so entries find them by path.
        foreach (var connection in connections.Where(c => string.Equals(Text(c, "ConnectionType"), "Group", StringComparison.OrdinalIgnoreCase)))
        {
            var name = Text(connection, "Name");
            var group = Text(connection, "Group");
            var path = FolderPath(group, name);
            if (path.Length == 0)
            {
                continue;
            }

            var item = EnsureFolder(package, folders, path);
            var folder = (FolderEntry)item.Entry;
            folder.FolderType = ParseFolderType(Text(connection, "GroupDetails/GroupType") ?? Text(connection, "GroupType"));
            folder.Description = Text(connection, "Description") ?? string.Empty;
            for (var i = 1; i <= FolderEntry.CustomFieldCount; i++)
            {
                folder.CustomFields[i - 1].Title = Deep(connection, $"CustomField{i}Title") ?? string.Empty;
                folder.CustomFields[i - 1].Value = Deep(connection, $"CustomField{i}Value") ?? string.Empty;
            }
        }

        foreach (var connection in connections)
        {
            var type = Text(connection, "ConnectionType") ?? string.Empty;
            if (type.Equals("Group", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = Text(connection, "Name") ?? string.Empty;
            if (type.Equals("CyberArkJump", StringComparison.OrdinalIgnoreCase))
            {
                package.PsmServers.Add(new PsmServerRef
                {
                    Key = Text(connection, "ID") ?? name,
                    Name = name,
                    Host = Text(connection, "CyberArkPSM/CyberArkServer") ?? Text(connection, "Host") ?? Text(connection, "Url") ?? string.Empty,
                });
                continue;
            }

            var parent = Text(connection, "Group") is { Length: > 0 } groupPath ? EnsureFolder(package, folders, Normalize(groupPath)).Entry.Id : (Guid?)null;
            var description = Text(connection, "Description") ?? string.Empty;
            var credentialKey = Text(connection, "CredentialConnectionID") ?? Text(connection, "CredentialConnectionSavedPath");
            ImportItem item;
            if (type.Equals("Credential", StringComparison.OrdinalIgnoreCase))
            {
                package.Items.Add(ReadCredential(connection, name, parent));
                continue;
            }

            if (type.StartsWith("RDP", StringComparison.OrdinalIgnoreCase) && ParsePsmShell(Deep(connection, "AlternateShell")) is { } shell)
            {
                // Older entries: plain RDP to the PSM server, the PSM command as alternate shell.
                var psmHost = Text(connection, "Url") ?? Text(connection, "Host") ?? string.Empty;
                var entry = new ConnectionEntry
                {
                    Name = name,
                    ParentId = parent,
                    Description = description,
                    Account = shell.Account,
                    TargetAddress = shell.Address,
                    Protocol = ConnectionComponents.ProtocolOf(shell.Component),
                };
                item = new ImportItem(entry)
                {
                    SourceType = type,
                    SourceKind = ImportKind.LegacyPsm,
                    PsmServerKey = LegacyServerKey(psmHost),
                    LegacyPsmHost = psmHost,
                    CredentialKey = credentialKey,
                };
                if (!ConnectionComponents.IsSupported(shell.Component))
                {
                    item.Unsupported = Loc.F("Import_UnsupportedComponent", shell.Component.Length == 0 ? "?" : shell.Component);
                }

                if (psmHost.Length > 0 && !package.PsmServers.Any(s => s.Key == item.PsmServerKey))
                {
                    package.PsmServers.Add(new PsmServerRef { Key = item.PsmServerKey!, Name = psmHost, Host = psmHost });
                }

                package.Items.Add(item);
                continue;
            }

            if (type.Equals("CyberArkPSM", StringComparison.OrdinalIgnoreCase))
            {
                var component = Text(connection, "CyberArkPSM/Component");
                if (string.IsNullOrWhiteSpace(component))
                {
                    var list = connection.Element("CyberArkPSM")?.Elements().FirstOrDefault(e => Is(e, "ComponentList"))?.Elements().Select(e => e.Value.Trim()).ToList();
                    component = list is { Count: 1 } ? list[0] : null;
                }

                var entry = new ConnectionEntry
                {
                    Name = name,
                    ParentId = parent,
                    Description = description,
                    Account = Text(connection, "CyberArkPSM/PrivilegedAccount") ?? Text(connection, "CyberArkPSM/UserName") ?? string.Empty,
                    TargetAddress = Text(connection, "CyberArkPSM/Host") ?? Text(connection, "Host") ?? Text(connection, "Url") ?? string.Empty,
                    Protocol = ConnectionComponents.ProtocolOf(component),
                };
                item = new ImportItem(entry)
                {
                    SourceType = type,
                    PsmServerKey = Text(connection, "CyberArkPSM/CyberArkJumpConnectionID"),
                };
                if (!ConnectionComponents.IsSupported(component ?? string.Empty))
                {
                    item.Unsupported = string.IsNullOrWhiteSpace(component) ? Loc.T("Import_NoComponent") : Loc.F("Import_UnsupportedComponent", component);
                }
            }
            else if (type.StartsWith("RDP", StringComparison.OrdinalIgnoreCase))
            {
                var entry = new RdpEntry
                {
                    Name = name,
                    ParentId = parent,
                    Description = description,
                    Host = Text(connection, "Url") ?? Text(connection, "Host") ?? Deep(connection, "Host") ?? string.Empty,
                };
                var user = Deep(connection, "UserName");
                if (credentialKey is not null)
                {
                    // Login from an RDM credential entry: Identifiants after the import.
                    entry.Credentials = new CredentialSettings { Mode = CredentialMode.KeePass };
                }
                else if (!string.IsNullOrWhiteSpace(user))
                {
                    var domain = Deep(connection, "Domain");
                    entry.Credentials = new CredentialSettings
                    {
                        Mode = CredentialMode.LoginPassword,
                        UserName = string.IsNullOrWhiteSpace(domain) || user.Contains('\\') || user.Contains('@') ? user : $"{domain}\\{user}",
                    };
                }

                item = new ImportItem(entry) { SourceType = type, SourceKind = ImportKind.RdpDirect, CredentialKey = credentialKey };
            }
            else
            {
                item = new ImportItem(new RdpEntry { Name = name, ParentId = parent, Description = description })
                {
                    SourceType = type,
                    Unsupported = Loc.F("Import_UnsupportedType", type.Length == 0 ? "?" : type),
                };
            }

            package.Items.Add(item);
        }

        AddMissingServers(package);
        LinkCredentials(package);
        DropCredentialFolders(package);
        package.SortParentsFirst();
        return package;
    }

    /// <summary>An RDM "Credential" entry: KeePass (base, entry, UUID) becomes Identifiants; other kinds are not supported.</summary>
    private static ImportItem ReadCredential(XElement connection, string name, Guid? parent)
    {
        var database = Deep(connection, "KeepassDatabase") ?? Deep(connection, "KeePassDatabase") ?? string.Empty;
        var entryName = Deep(connection, "KeepassName") ?? string.Empty;
        var uuid = (Deep(connection, "KeepassUuid") ?? string.Empty).Replace("-", string.Empty, StringComparison.Ordinal).Trim('{', '}');
        var kind = Deep(connection, "CredentialType") ?? string.Empty;
        var group = Normalize(Text(connection, "Group"));
        var item = new ImportItem(new RdpEntry { Name = name, ParentId = parent })
        {
            SourceType = "Credential",
            SourceKind = ImportKind.Credential,
            Credential = new ImportCredential
            {
                Key = Text(connection, "ID") ?? name,
                Name = name,
                SavedPath = group.Length > 0 ? $"{group}\\{name}" : name,
                DatabasePath = database,
                EntryPath = entryName.Replace('/', '\\'),
                Uuid = uuid,
            },
        };
        var isKeePass = kind.Contains("KeePass", StringComparison.OrdinalIgnoreCase) || database.Length > 0 || uuid.Length > 0;
        if (!isKeePass)
        {
            item.Unsupported = Loc.F("Import_UnsupportedCredential", kind.Length == 0 ? "?" : kind);
        }

        return item;
    }

    /// <summary>"psm /u ACCT /a FQDN /c PSM-RDP" (any order, quotes allowed); null when it is not a PSM command.</summary>
    public static (string Account, string Address, string Component)? ParsePsmShell(string? shell)
    {
        if (string.IsNullOrWhiteSpace(shell) || !PsmCommand().IsMatch(shell))
        {
            return null;
        }

        string Arg(string letter) =>
            PsmArgument().Matches(shell).Where(m => string.Equals(m.Groups[1].Value, letter, StringComparison.OrdinalIgnoreCase))
                .Select(m => m.Groups[3].Success ? m.Groups[3].Value : m.Groups[2].Value).FirstOrDefault()?.Trim() ?? string.Empty;

        var account = Arg("u");
        var address = Arg("a");
        return account.Length == 0 && address.Length == 0 ? null : (account, address, Arg("c"));
    }

    [GeneratedRegex(@"^\s*""?(?:[^""]*\\)?psm(?:\.exe)?""?\s", RegexOptions.IgnoreCase)]
    private static partial Regex PsmCommand();

    [GeneratedRegex(@"/([uac])\s+(""([^""]*)""|\S+)", RegexOptions.IgnoreCase)]
    private static partial Regex PsmArgument();

    /// <summary>Key of the PSM server of legacy entries: their RDP host.</summary>
    private static string LegacyServerKey(string host) => "host:" + host.ToLowerInvariant();

    /// <summary>Connections point to credentials by RDM ID, or by "Dossier\Nom": both lead to the credential's key.</summary>
    private static void LinkCredentials(ImportPackage package)
    {
        var credentials = package.Items.Where(i => i.Credential is not null).Select(i => i.Credential!).ToList();
        foreach (var item in package.Items.Where(i => i.CredentialKey is not null))
        {
            var key = item.CredentialKey!;
            var match = credentials.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase))
                ?? credentials.FirstOrDefault(c => string.Equals(Normalize(c.SavedPath), Normalize(key), StringComparison.CurrentCultureIgnoreCase))
                ?? credentials.FirstOrDefault(c => string.Equals(c.Name, key[(key.Replace('/', '\\').LastIndexOf('\\') + 1)..], StringComparison.CurrentCultureIgnoreCase));
            item.CredentialKey = match?.Key;
            if (match is null && item.Entry is RdpEntry rdp && rdp.Credentials.Mode == CredentialMode.KeePass)
            {
                // The credential is not in the file: the login stays to choose after the import.
                rdp.Credentials = new CredentialSettings { Mode = CredentialMode.KeePass };
            }
        }
    }

    /// <summary>Folders that hold only credentials ("_Credentials Keepass") are not created in the tree.</summary>
    private static void DropCredentialFolders(ImportPackage package)
    {
        var byId = package.Items.ToDictionary(i => i.Entry.Id);
        bool Under(ImportItem item, Guid folder)
        {
            var seen = new HashSet<Guid>();
            for (var p = item.Entry.ParentId; p is { } id && seen.Add(id); p = byId.TryGetValue(id, out var parent) ? parent.Entry.ParentId : null)
            {
                if (id == folder)
                {
                    return true;
                }
            }

            return false;
        }

        var drop = package.Items.Where(f => f.IsFolder
            && package.Items.Any(i => i.IsCredential && Under(i, f.Entry.Id))
            && !package.Items.Any(i => !i.IsFolder && !i.IsCredential && Under(i, f.Entry.Id))).ToList();
        foreach (var folder in drop)
        {
            package.Items.Remove(folder);
        }

        var dropped = drop.Select(f => f.Entry.Id).ToHashSet();
        foreach (var item in package.Items.Where(i => i.Entry.ParentId is { } p && dropped.Contains(p)))
        {
            item.Entry.ParentId = null;
        }
    }

    /// <summary>Writes <paramref name="set"/> as an RDM export: folders, one "CyberArk PSM server" per platform used, then the entries.</summary>
    public static string Write(ExportSet set, Workspace workspace)
    {
        var root = new XElement("ArrayOfConnection");
        var paths = set.Paths(workspace);
        foreach (var folder in set.Entries.OfType<FolderEntry>())
        {
            var element = new XElement("Connection");
            // RDM has no vSphere folder type: a plain folder there.
            if (folder.FolderType is not (FolderType.Folder or FolderType.VSphere))
            {
                element.Add(new XElement("GroupDetails", new XElement("GroupType", folder.FolderType == FolderType.Application ? "Customer" : folder.FolderType.ToString())));
            }

            element.Add(
                new XElement("ConnectionType", "Group"),
                new XElement("Group", paths[folder.Id]),
                new XElement("ID", folder.Id),
                new XElement("Name", folder.Name));
            AddDescription(element, folder);
            var fields = folder.CustomFields.Select((f, i) => (f, i)).Where(x => x.f.Title.Length > 0 || x.f.Value.Length > 0).ToList();
            if (fields.Count > 0)
            {
                element.Add(new XElement("MetaInformation", fields.SelectMany(x => new[]
                {
                    new XElement($"CustomField{x.i + 1}Title", x.f.Title),
                    new XElement($"CustomField{x.i + 1}Value", x.f.Value),
                })));
            }

            root.Add(element);
        }

        var servers = new Dictionary<string, Guid>();
        foreach (var platform in set.Entries.OfType<ConnectionEntry>().Select(workspace.EffectivePlatform).Where(p => p is not null).DistinctBy(p => p!.Id))
        {
            var id = Guid.NewGuid();
            servers[platform!.Id] = id;
            root.Add(new XElement(
                "Connection",
                new XElement(
                    "CyberArkPSM",
                    new XElement("ComponentList", ConnectionComponents.Supported.Select(c => new XElement("string", c))),
                    new XElement("CyberArkServer", platform.PsmHost)),
                new XElement("ConnectionType", "CyberArkJump"),
                new XElement("ID", id),
                new XElement("Name", platform.Name)));
        }

        foreach (var session in set.Entries.OfType<SessionEntry>())
        {
            var parentPath = session.ParentId is { } parent && paths.TryGetValue(parent, out var p) ? p : string.Empty;
            var element = new XElement("Connection");
            if (session is ConnectionEntry connection)
            {
                var psm = new XElement("CyberArkPSM", new XElement("Component", connection.ConnectionComponent));
                if (workspace.EffectivePlatform(connection) is { } platform)
                {
                    psm.Add(new XElement("CyberArkJumpConnectionID", servers[platform.Id]));
                }

                psm.Add(new XElement("Host", connection.TargetAddress), new XElement("PrivilegedAccount", connection.Account));
                element.Add(psm, new XElement("ConnectionType", "CyberArkPSM"));
            }
            else if (session is RdpEntry rdp)
            {
                element.Add(new XElement("ConnectionType", "RDPConfigured"));
                if (rdp.Credentials.Mode == CredentialMode.LoginPassword && rdp.Credentials.UserName.Length > 0)
                {
                    element.Add(new XElement("RDP", new XElement("UserName", rdp.Credentials.UserName)));
                }
            }

            if (parentPath.Length > 0)
            {
                element.Add(new XElement("Group", parentPath));
            }

            element.Add(new XElement("ID", session.Id), new XElement("Name", session.Name), new XElement("OpenEmbedded", "true"));
            if (session is RdpEntry r)
            {
                element.Add(new XElement("Url", r.Host));
            }

            AddDescription(element, session);
            root.Add(element);
        }

        var document = new XDocument(new XDeclaration("1.0", "utf-8", null), root);
        var builder = new StringBuilder();
        using (var writer = new Utf8StringWriter(builder))
        {
            document.Save(writer);
        }

        return builder.ToString();
    }

    /// <summary>Key of the PSM sessions that name no PSM server at all.</summary>
    public const string NoServerKey = "(none)";

    /// <summary>
    /// A PSM session may point to a PSM server entry that is not in the file (folder exported alone),
    /// or to none: it still gets a line in the preview, so the user picks the ADM platform.
    /// </summary>
    private static void AddMissingServers(ImportPackage package)
    {
        foreach (var item in package.Items.Where(i => i.Entry is ConnectionEntry))
        {
            if (string.IsNullOrWhiteSpace(item.PsmServerKey))
            {
                item.PsmServerKey = NoServerKey;
            }

            var key = item.PsmServerKey!;
            if (package.PsmServers.Any(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            package.PsmServers.Add(new PsmServerRef
            {
                Key = key,
                Name = key == NoServerKey
                    ? Loc.T("Import_NoServer")
                    : Loc.F("Import_MissingServer", key.Length > 8 ? key[..8] : key),
            });
        }
    }

    private static void AddDescription(XElement element, Entry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.Description))
        {
            element.Add(new XElement("Description", entry.Description));
        }
    }

    private static ImportItem EnsureFolder(ImportPackage package, Dictionary<string, ImportItem> folders, string path)
    {
        if (folders.TryGetValue(path, out var existing))
        {
            return existing;
        }

        var cut = path.LastIndexOf('\\');
        var parent = cut > 0 ? EnsureFolder(package, folders, path[..cut]).Entry.Id : (Guid?)null;
        var item = new ImportItem(new FolderEntry { Name = path[(cut + 1)..], ParentId = parent }) { SourceType = "Group" };
        folders[path] = item;
        package.Items.Add(item);
        return item;
    }

    /// <summary>Path of a "Group" connection: its &lt;Group&gt; usually ends with its own name; some exports give only the parent.</summary>
    private static string FolderPath(string? group, string? name)
    {
        group = Normalize(group);
        name = (name ?? string.Empty).Trim();
        if (group.Length == 0)
        {
            return name;
        }

        var last = group[(group.LastIndexOf('\\') + 1)..];
        return name.Length == 0 || string.Equals(last, name, StringComparison.OrdinalIgnoreCase) ? group : $"{group}\\{name}";
    }

    private static string Normalize(string? path) =>
        string.Join('\\', (path ?? string.Empty).Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>RDM group type: "Customer" becomes an Application folder; unknown types a plain folder.</summary>
    private static FolderType ParseFolderType(string? value) => FolderTypeJsonConverter.Parse(value);

    private static bool Is(XElement element, string name) =>
        string.Equals(element.Name.LocalName, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Text of a child by path ("CyberArkPSM/Host"), any case; null when missing or empty.</summary>
    private static string? Text(XElement element, string path)
    {
        XElement? current = element;
        foreach (var part in path.Split('/'))
        {
            current = current?.Elements().FirstOrDefault(e => Is(e, part));
        }

        var value = current?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    /// <summary>First non-empty element of that name anywhere below (fields RDM nests in sub-sections).</summary>
    private static string? Deep(XElement element, string name) =>
        element.Descendants().Where(e => Is(e, name) && !e.HasElements).Select(e => e.Value.Trim()).FirstOrDefault(v => v.Length > 0);

    private sealed class Utf8StringWriter : StringWriter
    {
        public Utf8StringWriter(StringBuilder builder)
            : base(builder)
        {
        }

        public override Encoding Encoding => Encoding.UTF8;
    }
}
