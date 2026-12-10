using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Adm.Core.Models;
using Adm.Core.Psm;

namespace Adm.Core.Transfer;

/// <summary>
/// Microsoft .rdp files. A file whose alternate shell is "psm /u … /a … /c …" is a CyberArk PSM
/// connection (its full address is the PSM); any other file is a direct RDP entry.
/// </summary>
public static partial class RdpFileFormat
{
    public static ImportPackage Read(IEnumerable<(string FileName, string Content)> files)
    {
        var package = new ImportPackage { Format = TransferFormat.Rdp };
        var names = new List<string>();
        foreach (var (fileName, content) in files)
        {
            names.Add(Path.GetFileName(fileName));
            var values = Parse(content);
            var address = values.GetValueOrDefault("full address") ?? string.Empty;
            var host = StripPort(address);
            var name = Path.GetFileNameWithoutExtension(fileName);
            var shell = values.GetValueOrDefault("alternate shell") ?? string.Empty;
            if (shell.TrimStart().StartsWith("psm ", StringComparison.OrdinalIgnoreCase))
            {
                var args = PsmArguments(shell);
                var component = args.GetValueOrDefault("c") ?? ConnectionComponents.Rdp;
                var entry = new ConnectionEntry
                {
                    Name = name,
                    Account = args.GetValueOrDefault("u") ?? string.Empty,
                    TargetAddress = args.GetValueOrDefault("a") ?? string.Empty,
                    Protocol = ConnectionComponents.ProtocolOf(component),
                };
                var item = new ImportItem(entry) { SourceType = "PSM", PsmServerKey = "rdp:" + host.ToLowerInvariant() };
                if (!ConnectionComponents.All.Contains(component, StringComparer.OrdinalIgnoreCase))
                {
                    item.Unsupported = Localization.Loc.F("Import_UnsupportedComponent", component);
                }

                if (!package.PsmServers.Any(s => s.Key == item.PsmServerKey))
                {
                    package.PsmServers.Add(new PsmServerRef { Key = item.PsmServerKey, Name = host, Host = host });
                }

                package.Items.Add(item);
            }
            else
            {
                var entry = new RdpEntry { Name = name, Host = host };
                if (values.GetValueOrDefault("username") is { Length: > 0 } user)
                {
                    entry.Credentials = new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = user };
                }

                package.Items.Add(new ImportItem(entry) { SourceType = "RDP" });
            }
        }

        package.SourceName = string.Join(", ", names);
        return package;
    }

    /// <summary>One .rdp file for a session entry (variables already replaced, since mstsc does not know them).</summary>
    public static string Write(SessionEntry session, Workspace workspace)
    {
        var lines = new List<string>();
        var options = workspace.EffectiveOptions(session);
        if (session is ConnectionEntry connection)
        {
            var resolved = workspace.Resolve(connection);
            var platform = resolved.Platform;
            var address = platform is null ? string.Empty : platform.RdpPort == 3389 ? platform.PsmHost : $"{platform.PsmHost}:{platform.RdpPort}";
            lines.Add($"full address:s:{address}");
            lines.Add($"alternate shell:s:{SafeCommand(resolved.Account, resolved.TargetAddress, connection.ConnectionComponent)}");
            lines.Add("prompt for credentials:i:1");
        }
        else if (session is RdpEntry rdp)
        {
            var resolved = workspace.Resolve(rdp);
            lines.Add($"full address:s:{resolved.Host}");
            if (resolved.UserName.Length > 0)
            {
                lines.Add($"username:s:{resolved.UserName}");
            }
        }

        lines.Add($"screen mode id:i:{(options.StartFullScreen ? 2 : 1)}");
        lines.Add($"redirectclipboard:i:{(options.RedirectClipboard ? 1 : 0)}");
        lines.Add($"redirectdrives:i:{(options.RedirectDrives ? 1 : 0)}");
        lines.Add($"redirectprinters:i:{(options.RedirectPrinters ? 1 : 0)}");
        lines.Add($"redirectsmartcards:i:{(options.RedirectSmartCards ? 1 : 0)}");
        lines.Add($"dynamic resolution:i:{(options.AutoResize ? 1 : 0)}");
        return string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>A .zip with one .rdp per session, in folders like the tree.</summary>
    public static void WriteZip(ExportSet set, Workspace workspace, Stream output)
    {
        var paths = set.Paths(workspace);
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var session in set.Entries.OfType<SessionEntry>())
        {
            var folder = session.ParentId is { } parent && paths.TryGetValue(parent, out var p)
                ? string.Join('/', p.Split('\\').Select(SafeName)) + "/"
                : string.Empty;
            var path = folder + SafeName(session.Name) + ".rdp";
            for (var i = 2; !used.Add(path); i++)
            {
                path = $"{folder}{SafeName(session.Name)} ({i}).rdp";
            }

            using var writer = new StreamWriter(zip.CreateEntry(path).Open(), new UnicodeEncoding(false, true));
            writer.Write(Write(session, workspace));
        }
    }

    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var safe = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return safe.Length == 0 ? "_" : safe;
    }

    private static string SafeCommand(string account, string address, string component)
    {
        try
        {
            return PsmCommandBuilder.BuildStartProgram(account, address, component);
        }
        catch (ArgumentException)
        {
            return $"psm /u {account} /a {address} /c {component}";
        }
    }

    private static Dictionary<string, string> Parse(string content)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in content.Split('\n'))
        {
            var parts = line.TrimEnd('\r').Split(':', 3);
            if (parts.Length == 3 && !values.ContainsKey(parts[0].Trim()))
            {
                values[parts[0].Trim()] = parts[2].Trim();
            }
        }

        return values;
    }

    private static string StripPort(string address)
    {
        address = address.Trim();
        var colon = address.LastIndexOf(':');
        return colon > 0 && !address.Contains(']') && int.TryParse(address[(colon + 1)..], out _) ? address[..colon] : address;
    }

    /// <summary>"/u", "/a", "/c" values of "psm /u acct /a host /c PSM-RDP" (values may be quoted).</summary>
    private static Dictionary<string, string> PsmArguments(string shell)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in PsmArgument().Matches(shell))
        {
            result[match.Groups["k"].Value] = match.Groups["q"].Success ? match.Groups["q"].Value : match.Groups["v"].Value;
        }

        return result;
    }

    [GeneratedRegex(@"/(?<k>[uac])\s+(?:""(?<q>[^""]*)""|(?<v>\S+))", RegexOptions.IgnoreCase)]
    private static partial Regex PsmArgument();
}
