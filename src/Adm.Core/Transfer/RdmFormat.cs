using System.Text;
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
public static class RdmFormat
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
            ImportItem item;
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
                if (!ConnectionComponents.All.Contains(component ?? string.Empty, StringComparer.OrdinalIgnoreCase))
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
                if (!string.IsNullOrWhiteSpace(user))
                {
                    var domain = Deep(connection, "Domain");
                    entry.Credentials = new CredentialSettings
                    {
                        Mode = CredentialMode.LoginPassword,
                        UserName = string.IsNullOrWhiteSpace(domain) || user.Contains('\\') || user.Contains('@') ? user : $"{domain}\\{user}",
                    };
                }

                item = new ImportItem(entry) { SourceType = type };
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
        package.SortParentsFirst();
        return package;
    }

    /// <summary>Writes <paramref name="set"/> as an RDM export: folders, one "CyberArk PSM server" per platform used, then the entries.</summary>
    public static string Write(ExportSet set, Workspace workspace)
    {
        var root = new XElement("ArrayOfConnection");
        var paths = set.Paths(workspace);
        foreach (var folder in set.Entries.OfType<FolderEntry>())
        {
            var element = new XElement("Connection");
            if (folder.FolderType != FolderType.Folder)
            {
                element.Add(new XElement("GroupDetails", new XElement("GroupType", folder.FolderType.ToString())));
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
                    new XElement("ComponentList", ConnectionComponents.All.Select(c => new XElement("string", c))),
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

    private static FolderType ParseFolderType(string? value) =>
        Enum.TryParse<FolderType>(value, true, out var type) ? type : FolderType.Folder;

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
