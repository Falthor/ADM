using System.Globalization;
using System.Text;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.Core.Transfer;

/// <summary>
/// Spreadsheet file (.csv), separator ";" or "," detected, columns found by their title in
/// French or English (Nom/Name, Dossier/Folder, Type, Hôte/Host, Plateforme/Platform, Compte/Account…).
/// </summary>
public static class CsvFormat
{
    private static readonly string[] Header = { "Nom", "Dossier", "Type", "Hote", "Plateforme", "Compte", "Composant", "Description", "Adresse resolue" };

    private static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["name"] = new[] { "nom", "name", "entree", "entry", "serveur", "server" },
        ["folder"] = new[] { "dossier", "folder", "chemin", "path", "groupe", "group" },
        ["type"] = new[] { "type", "connectiontype" },
        ["host"] = new[] { "hote", "host", "fqdn", "cible", "target", "adresse", "address", "hostname", "url" },
        ["platform"] = new[] { "plateforme", "platform", "psm", "serveurpsm", "psmserver" },
        ["account"] = new[] { "compte", "account", "login", "utilisateur", "user", "username", "privilegedaccount" },
        ["component"] = new[] { "composant", "component", "protocole", "protocol" },
        ["description"] = new[] { "description", "commentaire", "comment", "notes" },
    };

    public static ImportPackage Read(string text, string sourceName)
    {
        var rows = Parse(text);
        if (rows.Count < 2)
        {
            throw new TransferException(Loc.T("Import_CsvEmpty"));
        }

        var columns = new Dictionary<string, int>();
        for (var i = 0; i < rows[0].Count; i++)
        {
            var title = Simplify(rows[0][i]);
            foreach (var (field, names) in Aliases)
            {
                if (!columns.ContainsKey(field) && names.Contains(title))
                {
                    columns[field] = i;
                }
            }
        }

        if (!columns.ContainsKey("name") || !columns.ContainsKey("host"))
        {
            throw new TransferException(Loc.T("Import_CsvColumns"));
        }

        var package = new ImportPackage { Format = TransferFormat.Csv, SourceName = sourceName };
        var folders = new Dictionary<string, ImportItem>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows.Skip(1))
        {
            string Cell(string field) => columns.TryGetValue(field, out var i) && i < row.Count ? Unneutralize(row[i].Trim()) : string.Empty;
            var name = Cell("name");
            if (name.Length == 0 && Cell("host").Length == 0)
            {
                continue;
            }

            var path = string.Join('\\', Cell("folder").Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            var parent = path.Length > 0 ? Folder(package, folders, path).Entry.Id : (Guid?)null;
            var type = Simplify(Cell("type"));
            var component = Cell("component");
            var platform = Cell("platform");
            var direct = type.Contains("rdp") && !type.Contains("psm") || type.Length == 0 && platform.Length == 0 && component.Length == 0;
            if (direct)
            {
                var entry = new RdpEntry { Name = name, ParentId = parent, Host = Cell("host"), Description = Cell("description") };
                if (Cell("account") is { Length: > 0 } user)
                {
                    entry.Credentials = new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = user };
                }

                package.Items.Add(new ImportItem(entry) { SourceType = "RDP" });
                continue;
            }

            component = component.Length == 0 ? ConnectionComponents.Rdp
                : component.Contains("ssh", StringComparison.OrdinalIgnoreCase) && !component.StartsWith("PSM-", StringComparison.OrdinalIgnoreCase) ? ConnectionComponents.Ssh
                : component.Equals("rdp", StringComparison.OrdinalIgnoreCase) ? ConnectionComponents.Rdp
                : component.Equals("vsphere", StringComparison.OrdinalIgnoreCase) ? ConnectionComponents.VSphere
                : component;
            var connection = new ConnectionEntry
            {
                Name = name,
                ParentId = parent,
                TargetAddress = Cell("host"),
                Account = Cell("account"),
                Description = Cell("description"),
                Protocol = ConnectionComponents.ProtocolOf(component),
            };
            var item = new ImportItem(connection) { SourceType = "PSM" };
            if (!ConnectionComponents.IsSupported(component))
            {
                item.Unsupported = Loc.F("Import_UnsupportedComponent", component);
            }

            if (platform.Length > 0)
            {
                item.PsmServerKey = "csv:" + platform.ToLowerInvariant();
                if (!package.PsmServers.Any(s => s.Key == item.PsmServerKey))
                {
                    package.PsmServers.Add(new PsmServerRef { Key = item.PsmServerKey, Name = platform, Host = platform });
                }
            }

            package.Items.Add(item);
        }

        package.SortParentsFirst();
        return package;
    }

    /// <summary>Inventory with the raw values (variables kept, so the file can be imported back) and the resolved address.</summary>
    public static string Write(ExportSet set, Workspace workspace)
    {
        var paths = set.Paths(workspace);
        var builder = new StringBuilder();
        AppendRow(builder, Header.Select(Display));
        foreach (var session in set.Entries.OfType<SessionEntry>())
        {
            var folder = session.ParentId is { } parent && paths.TryGetValue(parent, out var p) ? p : string.Empty;
            var row = session switch
            {
                ConnectionEntry c => new[]
                {
                    c.Name, folder, "PSM", c.TargetAddress, workspace.EffectivePlatform(c)?.Name ?? string.Empty, c.Account, c.ConnectionComponent, c.Description, workspace.AddressOf(c),
                },
                RdpEntry r => new[]
                {
                    r.Name, folder, "RDP", r.Host, string.Empty, r.Credentials.Mode == CredentialMode.LoginPassword ? r.Credentials.UserName : string.Empty,
                    string.Empty, r.Description, workspace.AddressOf(r),
                },
                _ => Array.Empty<string>(),
            };
            AppendRow(builder, row);
        }

        return builder.ToString();
    }

    /// <summary>Empty file with the columns and two example lines, for "Télécharger le modèle".</summary>
    public static string Template()
    {
        var builder = new StringBuilder();
        AppendRow(builder, Header.Take(8).Select(Display));
        AppendRow(builder, new[] { "SRV-APP01", "Production\\Windows", "PSM", "srv-app01.corp.local", "PSM Production", "$SUPPORT_WIN$", "PSM-RDP", string.Empty });
        AppendRow(builder, new[] { "LAB-TEST", "Recette", "RDP", "10.0.0.20", string.Empty, "CORP\\jdupont", string.Empty, string.Empty });
        return builder.ToString();
    }

    private static string Display(string title) => title switch
    {
        "Hote" => "Hôte",
        "Adresse resolue" => "Adresse résolue",
        _ => title,
    };

    private static void AppendRow(StringBuilder builder, IEnumerable<string> cells)
    {
        builder.Append(string.Join(';', cells.Select(Quote))).Append("\r\n");
    }

    private static string Quote(string value)
    {
        value = Neutralize(value);
        return value.IndexOfAny(new[] { ';', '"', '\n', '\r', ',' }) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }

    /// <summary>First characters Excel reads as a formula (CSV injection).</summary>
    private static readonly char[] FormulaStarts = { '=', '+', '-', '@', '\t', '\r' };

    /// <summary>A cell Excel would run as a formula gets a leading apostrophe ("=cmd…" → "'=cmd…"), shown as text.</summary>
    public static string Neutralize(string value) =>
        value.Length > 0 && Array.IndexOf(FormulaStarts, value[0]) >= 0 ? "'" + value : value;

    /// <summary>Removes the apostrophe <see cref="Neutralize"/> added, when ADM reads its own CSV back.</summary>
    public static string Unneutralize(string value) =>
        value.Length > 1 && value[0] == '\'' && Array.IndexOf(FormulaStarts, value[1]) >= 0 ? value[1..] : value;

    private static ImportItem Folder(ImportPackage package, Dictionary<string, ImportItem> folders, string path)
    {
        if (folders.TryGetValue(path, out var existing))
        {
            return existing;
        }

        var cut = path.LastIndexOf('\\');
        var parent = cut > 0 ? Folder(package, folders, path[..cut]).Entry.Id : (Guid?)null;
        var item = new ImportItem(new FolderEntry { Name = path[(cut + 1)..], ParentId = parent }) { SourceType = "Folder" };
        folders[path] = item;
        package.Items.Add(item);
        return item;
    }

    /// <summary>Lower case, no accents, no spaces or punctuation: "Hôte" → "hote", "Privileged account" → "privilegedaccount".</summary>
    private static string Simplify(string text)
    {
        var builder = new StringBuilder();
        foreach (var c in text.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }

    /// <summary>CSV rows; the separator is the one of ';', ',' or tab most used in the first line. Quotes as in Excel.</summary>
    private static List<List<string>> Parse(string text)
    {
        text = text.TrimStart('﻿');
        var firstLine = text.Split('\n')[0];
        var separator = new[] { ';', ',', '\t' }.OrderByDescending(c => firstLine.Count(x => x == c)).First();
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"' && cell.Length == 0)
            {
                quoted = true;
            }
            else if (c == separator)
            {
                row.Add(cell.ToString());
                cell.Clear();
            }
            else if (c == '\n')
            {
                row.Add(cell.ToString().TrimEnd('\r'));
                cell.Clear();
                if (row.Any(x => x.Length > 0))
                {
                    rows.Add(row);
                }

                row = new List<string>();
            }
            else
            {
                cell.Append(c);
            }
        }

        row.Add(cell.ToString().TrimEnd('\r'));
        if (row.Any(x => x.Length > 0))
        {
            rows.Add(row);
        }

        return rows;
    }
}
