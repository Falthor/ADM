using System.Text.Json;
using Adm.Core.Localization;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.Core.Transfer;

/// <summary>ADM's own export file: entries as stored by ADM, optional variables, optional passwords.</summary>
public sealed class AdmExportFile
{
    public const string FormatName = "adm-export";

    public string Format { get; set; } = FormatName;

    public int Version { get; set; } = 1;

    public DateTimeOffset Exported { get; set; } = DateTimeOffset.Now;

    public List<Entry> Entries { get; set; } = new();

    /// <summary>Variables used by the entries; values are empty unless the user chose to include them.</summary>
    public List<UserVariable> Variables { get; set; } = new();

    /// <summary>Set when passwords are included, protected by an export password.</summary>
    public ExportProtection? Protection { get; set; }
}

public static class AdmJsonFormat
{
    /// <summary>
    /// Writes the export. Passwords are only written when <paramref name="exportPassword"/> is given:
    /// read with <paramref name="unprotect"/> (DPAPI) and protected again with that password.
    /// </summary>
    public static string Write(ExportSet set, IEnumerable<UserVariable> variables, bool withVariableValues, string? exportPassword, Func<string, string?> unprotect)
    {
        var file = new AdmExportFile();
        byte[]? key = null;
        if (!string.IsNullOrEmpty(exportPassword))
        {
            (file.Protection, key) = ExportProtection.Create(exportPassword);
        }

        foreach (var entry in set.Entries)
        {
            var copy = EntryCloner.Clone(entry);
            if (copy.ParentId == set.TopParentId)
            {
                copy.ParentId = null;
            }

            foreach (var credentials in CredentialsOf(copy))
            {
                var plain = credentials.ProtectedPassword.Length > 0 && key is not null ? unprotect(credentials.ProtectedPassword) : null;
                credentials.ProtectedPassword = string.IsNullOrEmpty(plain) ? string.Empty : ExportProtection.Encrypt(plain, key!);

                // KeePass Identifiants are personal (Paramètres > KeePass): the receiver picks his own.
                credentials.KeePassCredentialId = null;
                credentials.KeePassEntry = null;
            }

            if (copy is ConnectionEntry connection)
            {
                connection.PsmCredentialId = null;
            }

            file.Entries.Add(copy);
        }

        var used = VariableScanner.UserVariables(file.Entries);
        var known = variables.ToList();
        foreach (var name in used)
        {
            var value = known.FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
            file.Variables.Add(new UserVariable { Name = name, Value = withVariableValues ? value : string.Empty });
        }

        return JsonSerializer.Serialize(file, JsonFile.Options);
    }

    public static ImportPackage Read(string json, string sourceName)
    {
        AdmExportFile? file;
        try
        {
            file = JsonSerializer.Deserialize<AdmExportFile>(json, JsonFile.Options);
        }
        catch (JsonException)
        {
            file = null;
        }

        if (file is null || !string.Equals(file.Format, AdmExportFile.FormatName, StringComparison.OrdinalIgnoreCase))
        {
            throw new TransferException(Loc.T("Import_JsonUnreadable"));
        }

        if (file.Protection is { } protection && !protection.IsWellFormed())
        {
            throw new TransferException(Loc.T("Export_BadProtection"));
        }

        var package = new ImportPackage { Format = TransferFormat.Json, SourceName = sourceName, Protection = file.Protection };
        var ids = file.Entries.Select(e => e.Id).ToHashSet();
        foreach (var entry in file.Entries)
        {
            if (entry.ParentId is { } parent && !ids.Contains(parent))
            {
                entry.ParentId = null;
            }

            var item = new ImportItem(entry) { SourceType = entry switch { FolderEntry => "Folder", ConnectionEntry => "PSM", _ => "RDP" } };
            var platformId = entry switch { ConnectionEntry c => c.PlatformId, FolderEntry f => f.PlatformId, _ => null };
            if (!string.IsNullOrEmpty(platformId))
            {
                item.PsmServerKey = "platform:" + platformId;
                if (!package.PsmServers.Any(s => s.Key == item.PsmServerKey))
                {
                    package.PsmServers.Add(new PsmServerRef { Key = item.PsmServerKey, Name = platformId, Host = string.Empty });
                }
            }

            package.Items.Add(item);
        }

        package.Variables.AddRange(file.Variables);
        package.SortParentsFirst();
        return package;
    }

    /// <summary>Credentials blocks of an entry (RDP entry, folder), whose passwords the export handles.</summary>
    public static IEnumerable<CredentialSettings> CredentialsOf(Entry entry) => entry switch
    {
        RdpEntry r => new[] { r.Credentials },
        FolderEntry { Credentials: { } c } => new[] { c },
        _ => Array.Empty<CredentialSettings>(),
    };
}
