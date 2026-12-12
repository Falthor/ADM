using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Adm.Core.Logging;

/// <summary>Severity of a journal line. Debug lines are written only when the user (or IT) turns them on.</summary>
public enum AdmLogLevel
{
    Debug = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}

/// <summary>Categories of the journal (column "Catégorie" of the Journal tab).</summary>
public static class LogCategory
{
    public const string App = "App";
    public const string Config = "Config";
    public const string Connection = "Connexion";
    public const string KeePass = "KeePass";
    public const string Keeper = "Keeper";
    public const string Pvwa = "PVWA";
    public const string Transfer = "Import/Export";
    public const string Storage = "Stockage";
    public const string Security = "Sécurité";

    public static IReadOnlyList<string> All { get; } = new[] { App, Config, Connection, KeePass, Keeper, Pvwa, Transfer, Storage, Security };
}

/// <summary>
/// ADM's journal: one file per day in %LOCALAPPDATA%\ADM\logs (adm-YYYY-MM-DD.log), written in the
/// background so that it never slows down nor breaks the application. Lines carry IDs (base, entry,
/// session) and never names, passwords, tokens, cookies, SAML responses or private keys.
/// Line format: <c>2026-12-11 22:04:17.123 WARN  [Connexion] base=… entry=… session=… message</c>;
/// the technical detail (exception and stack) follows on lines starting with four spaces.
/// </summary>
public static class AdmLog
{
    public const int DefaultRetentionDays = 14;
    public const long MaxBytesPerDay = 10L * 1024 * 1024;
    public const string FilePrefix = "adm-";
    public const string PluginFilePrefix = "keepass-bridge-";

    private static readonly ConcurrentQueue<string> Queue = new();
    private static readonly AutoResetEvent Signal = new(false);
    private static readonly object WriteGate = new();
    private static Thread? _worker;
    private static int _lost;
    private static bool _capReached;
    private static string? _capDay;

    /// <summary>Folder of the journal files. Tests point it elsewhere.</summary>
    public static string Folder { get; set; } = DefaultFolder;

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "logs");

    /// <summary>Lowest level written. Info by default.</summary>
    public static AdmLogLevel MinLevel { get; set; } = AdmLogLevel.Info;

    public static int RetentionDays { get; private set; } = DefaultRetentionDays;

    /// <summary>Id of the entries file in use (DataFile.Id), added to every line as base=….</summary>
    public static Guid? BaseId { get; set; }

    /// <summary>Lines not written since the start (disk full, folder refused...): shown in Paramètres › Journal.</summary>
    public static int LostLines => _lost;

    /// <summary>Clock of the lines; tests replace it.</summary>
    public static Func<DateTime> Now { get; set; } = () => DateTime.Now;

    /// <summary>When false, lines are written at once (tests); the application writes in the background.</summary>
    public static bool Background { get; set; } = true;

    public static bool IsDebug => MinLevel <= AdmLogLevel.Debug;

    /// <summary>Applies the level and the retention (IT keys logLevel and logRetentionDays) and deletes older files.</summary>
    public static void Configure(AdmLogLevel level, int retentionDays)
    {
        MinLevel = level;
        RetentionDays = retentionDays is >= 1 and <= 365 ? retentionDays : DefaultRetentionDays;
        Purge();
    }

    /// <summary>"debug", "info", "warn"/"warning", "error" (any case); anything else gives <paramref name="fallback"/>.</summary>
    public static AdmLogLevel ParseLevel(string? text, AdmLogLevel fallback = AdmLogLevel.Info) =>
        (text ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "debug" => AdmLogLevel.Debug,
            "info" => AdmLogLevel.Info,
            "warn" or "warning" => AdmLogLevel.Warn,
            "error" => AdmLogLevel.Error,
            _ => fallback,
        };

    public static string LevelText(AdmLogLevel level) => level switch
    {
        AdmLogLevel.Debug => "DEBUG",
        AdmLogLevel.Info => "INFO",
        AdmLogLevel.Warn => "WARN",
        _ => "ERROR",
    };

    public static string FileOf(DateTime day) => Path.Combine(Folder, FilePrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");

    public static string PluginFileOf(DateTime day) => Path.Combine(Folder, PluginFilePrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");

    public static void Error(string category, string message, Exception? exception = null, Guid? entry = null, Guid? session = null) =>
        Write(AdmLogLevel.Error, category, message, exception, entry, session);

    public static void Warn(string category, string message, Exception? exception = null, Guid? entry = null, Guid? session = null) =>
        Write(AdmLogLevel.Warn, category, message, exception, entry, session);

    public static void Info(string category, string message, Guid? entry = null, Guid? session = null) =>
        Write(AdmLogLevel.Info, category, message, null, entry, session);

    public static void Debug(string category, string message, Exception? exception = null, Guid? entry = null, Guid? session = null) =>
        Write(AdmLogLevel.Debug, category, message, exception, entry, session);

    /// <summary>Adds a line. Never throws.</summary>
    public static void Write(AdmLogLevel level, string category, string message, Exception? exception = null, Guid? entry = null, Guid? session = null)
    {
        if (level < MinLevel)
        {
            return;
        }

        try
        {
            var line = Format(Now(), level, category, message, BaseId, entry, session, exception);
            if (!Background)
            {
                lock (WriteGate)
                {
                    Append(line);
                }

                return;
            }

            Queue.Enqueue(line);
            EnsureWorker();
            Signal.Set();
        }
        catch (Exception)
        {
            Interlocked.Increment(ref _lost);
        }
    }

    /// <summary>One journal line (and its detail lines). Line breaks in the message become spaces.</summary>
    public static string Format(DateTime time, AdmLogLevel level, string category, string message, Guid? baseId, Guid? entry, Guid? session, Exception? exception)
    {
        var text = new StringBuilder();
        text.Append(time.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ');
        text.Append(LevelText(level).PadRight(5)).Append(' ');
        text.Append('[').Append(category).Append("] ");
        if (baseId is { } b && b != Guid.Empty)
        {
            text.Append("base=").Append(b.ToString("D")).Append(' ');
        }

        if (entry is { } e && e != Guid.Empty)
        {
            text.Append("entry=").Append(e.ToString("D")).Append(' ');
        }

        if (session is { } s && s != Guid.Empty)
        {
            text.Append("session=").Append(s.ToString("D")).Append(' ');
        }

        text.Append(OneLine(message));
        if (exception is not null)
        {
            foreach (var detail in exception.ToString().Split('\n'))
            {
                var trimmed = detail.TrimEnd('\r');
                if (trimmed.Length > 0)
                {
                    text.Append(Environment.NewLine).Append("    ").Append(trimmed.TrimStart());
                }
            }
        }

        return text.ToString();
    }

    private static string OneLine(string message) =>
        (message ?? string.Empty).Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ').Trim();

    /// <summary>Writes every waiting line now (exit, tests, before reading the journal).</summary>
    public static void Flush()
    {
        lock (WriteGate)
        {
            Drain();
        }
    }

    private static void EnsureWorker()
    {
        if (_worker is not null)
        {
            return;
        }

        lock (WriteGate)
        {
            if (_worker is not null)
            {
                return;
            }

            _worker = new Thread(Run) { IsBackground = true, Name = "ADM journal", Priority = ThreadPriority.BelowNormal };
            _worker.Start();
        }
    }

    private static void Run()
    {
        while (true)
        {
            Signal.WaitOne(TimeSpan.FromSeconds(2));
            try
            {
                lock (WriteGate)
                {
                    Drain();
                }
            }
            catch (Exception)
            {
                // The journal never stops ADM.
            }
        }
    }

    private static void Drain()
    {
        if (Queue.IsEmpty)
        {
            return;
        }

        var text = new StringBuilder();
        while (Queue.TryDequeue(out var line))
        {
            text.Append(line).Append(Environment.NewLine);
        }

        AppendBlock(text.ToString());
    }

    private static void Append(string line) => AppendBlock(line + Environment.NewLine);

    private static void AppendBlock(string block)
    {
        var lines = block.Split('\n').Count(l => l.Length > 0 && !l.StartsWith("    ", StringComparison.Ordinal));
        try
        {
            var day = Now();
            var file = FileOf(day);
            var dayKey = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (_capDay != dayKey)
            {
                _capDay = dayKey;
                _capReached = false;
            }

            if (_capReached)
            {
                Interlocked.Add(ref _lost, lines);
                return;
            }

            Directory.CreateDirectory(Folder);
            var info = new FileInfo(file);
            if (info.Exists && info.Length > MaxBytesPerDay)
            {
                _capReached = true;
                File.AppendAllText(file, Format(day, AdmLogLevel.Warn, LogCategory.App,
                    "Journal du jour plein (10 Mo) : les lignes suivantes ne sont plus écrites jusqu'à demain.", BaseId, null, null, null) + Environment.NewLine, Encoding.UTF8);
                Interlocked.Add(ref _lost, lines);
                return;
            }

            var lost = Interlocked.Exchange(ref _lost, 0);
            if (lost > 0)
            {
                block = Format(day, AdmLogLevel.Warn, LogCategory.App,
                    $"{lost} ligne(s) du journal n'ont pas pu être écrites plus tôt.", BaseId, null, null, null) + Environment.NewLine + block;
            }

            File.AppendAllText(file, block, Encoding.UTF8);
        }
        catch (Exception)
        {
            Interlocked.Add(ref _lost, lines);
        }
    }

    /// <summary>Deletes journal files (ADM and KeePass plugin) older than the retention, and the old crash.log / ssh.log.</summary>
    public static void Purge()
    {
        try
        {
            if (!Directory.Exists(Folder))
            {
                return;
            }

            var limit = Now().Date.AddDays(-(RetentionDays - 1));
            foreach (var file in Directory.EnumerateFiles(Folder, "*.log"))
            {
                if (DayOf(file) is { } day && day < limit)
                {
                    File.Delete(file);
                }
            }

            var parent = Path.GetDirectoryName(Folder.TrimEnd(Path.DirectorySeparatorChar));
            if (parent is not null)
            {
                foreach (var old in new[] { "crash.log", "ssh.log", "ssh.old.log" })
                {
                    var path = Path.Combine(parent, old);
                    if (File.Exists(path) && File.GetLastWriteTime(path) < limit)
                    {
                        File.Delete(path);
                    }
                }
            }
        }
        catch (Exception)
        {
            // Old files stay: harmless.
        }
    }

    /// <summary>Day of a journal file from its name (adm-2026-12-11.log, keepass-bridge-2026-12-11.log), else null.</summary>
    public static DateTime? DayOf(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        foreach (var prefix in new[] { FilePrefix, PluginFilePrefix })
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                && DateTime.TryParseExact(name[prefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                return day;
            }
        }

        return null;
    }

    /// <summary>Days that have a journal file (ADM or plugin), newest first.</summary>
    public static IReadOnlyList<DateTime> Days()
    {
        try
        {
            if (!Directory.Exists(Folder))
            {
                return Array.Empty<DateTime>();
            }

            return Directory.EnumerateFiles(Folder, "*.log")
                .Select(DayOf)
                .Where(d => d is not null)
                .Select(d => d!.Value)
                .Distinct()
                .OrderByDescending(d => d)
                .ToList();
        }
        catch (Exception)
        {
            return Array.Empty<DateTime>();
        }
    }
}
