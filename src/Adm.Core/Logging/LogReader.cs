using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Adm.Core.Logging;

/// <summary>One line of the journal, as the Journal tab shows it.</summary>
public sealed class LogRecord
{
    public DateTime Time { get; init; }

    public AdmLogLevel Level { get; init; }

    public string Category { get; init; } = string.Empty;

    public Guid? BaseId { get; init; }

    public Guid? EntryId { get; init; }

    public Guid? SessionId { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>Technical detail (exception, stack) written under the line, or empty.</summary>
    public string Detail { get; set; } = string.Empty;

    /// <summary>"adm" or "keepass-bridge": which file the line comes from.</summary>
    public string Source { get; init; } = "adm";

    /// <summary>The line as written in the file (with its detail).</summary>
    public string Raw { get; set; } = string.Empty;

    /// <summary>True when the text or one of the IDs contains <paramref name="search"/> (case ignored).</summary>
    public bool Matches(string search)
    {
        if (string.IsNullOrWhiteSpace(search))
        {
            return true;
        }

        var s = search.Trim();
        return Raw.Contains(s, StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Reads the journal files of a day (ADM and KeePass plugin) and builds the support export.</summary>
public static class LogReader
{
    private static readonly Regex LineRegex = new(
        @"^(?<time>\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(\.\d{1,3})?) +(?<level>DEBUG|INFO|WARN|ERROR) +\[(?<cat>[^\]]*)\] ?(?<rest>.*)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex IdRegex = new(
        @"^(?<key>base|entry|session)=(?<id>[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}) ",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Every line of a day, ADM and plugin files merged by time. Unreadable files give no line.</summary>
    public static List<LogRecord> ReadDay(DateTime day)
    {
        AdmLog.Flush();
        var list = new List<LogRecord>();
        list.AddRange(Parse(ReadShared(AdmLog.FileOf(day)), "adm"));
        list.AddRange(Parse(ReadShared(AdmLog.PluginFileOf(day)), "keepass-bridge"));
        return list.OrderBy(r => r.Time).ToList();
    }

    /// <summary>Reads a file that ADM or KeePass may be writing at the same time.</summary>
    public static IEnumerable<string> ReadShared(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return Array.Empty<string>();
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            var lines = new List<string>();
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }

            return lines;
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>Turns journal lines into records; lines starting with spaces are the detail of the previous one.</summary>
    public static List<LogRecord> Parse(IEnumerable<string> lines, string source = "adm")
    {
        var list = new List<LogRecord>();
        LogRecord? last = null;
        foreach (var line in lines)
        {
            if (line.Length == 0)
            {
                continue;
            }

            var match = LineRegex.Match(line);
            if (!match.Success)
            {
                if (last is not null)
                {
                    last.Detail = last.Detail.Length == 0 ? line.Trim() : last.Detail + Environment.NewLine + line.Trim();
                    last.Raw += Environment.NewLine + line;
                }

                continue;
            }

            var rest = match.Groups["rest"].Value;
            Guid? baseId = null, entry = null, session = null;
            while (IdRegex.Match(rest) is { Success: true } id)
            {
                var value = Guid.Parse(id.Groups["id"].Value);
                switch (id.Groups["key"].Value)
                {
                    case "base": baseId = value; break;
                    case "entry": entry = value; break;
                    default: session = value; break;
                }

                rest = rest[id.Length..];
            }

            last = new LogRecord
            {
                Time = DateTime.TryParse(match.Groups["time"].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : default,
                Level = AdmLog.ParseLevel(match.Groups["level"].Value),
                Category = match.Groups["cat"].Value,
                BaseId = baseId,
                EntryId = entry,
                SessionId = session,
                Message = rest.Trim(),
                Source = source,
                Raw = line,
            };
            list.Add(last);
        }

        return list;
    }

    /// <summary>Counts of each level in a list of records.</summary>
    public static IReadOnlyDictionary<AdmLogLevel, int> Count(IEnumerable<LogRecord> records) =>
        records.GroupBy(r => r.Level).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>
    /// Zip for the support: the journal files of the day (IDs only, never names) and a diagnostics
    /// text. Returns the zip path.
    /// </summary>
    public static string ExportForSupport(DateTime day, string zipPath, string diagnostics)
    {
        AdmLog.Flush();
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in new[] { AdmLog.FileOf(day), AdmLog.PluginFileOf(day) })
        {
            var lines = ReadShared(file).ToList();
            if (lines.Count == 0)
            {
                continue;
            }

            var item = zip.CreateEntry(Path.GetFileName(file), CompressionLevel.Optimal);
            using var writer = new StreamWriter(item.Open(), new UTF8Encoding(false));
            foreach (var line in lines)
            {
                writer.WriteLine(line);
            }
        }

        if (!string.IsNullOrWhiteSpace(diagnostics))
        {
            var info = zip.CreateEntry("diagnostic.txt", CompressionLevel.Optimal);
            using var writer = new StreamWriter(info.Open(), new UTF8Encoding(false));
            writer.Write(diagnostics);
        }

        return zipPath;
    }
}
