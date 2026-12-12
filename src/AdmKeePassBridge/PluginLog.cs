using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AdmKeePassBridge
{
    /// <summary>
    /// Journal of the plugin, next to ADM's: %LOCALAPPDATA%\ADM\logs\keepass-bridge-YYYY-MM-DD.log,
    /// same line format (ADM's Journal tab shows it with category KeePass). Never a password, a
    /// master password, an entry title or a user name; KeePass UUIDs only. Never throws.
    /// </summary>
    internal static class PluginLog
    {
        private static readonly object Gate = new object();

        private static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "logs");

        public static void Info(string message) => Write("INFO", message, null);

        public static void Warn(string message, Exception exception = null) => Write("WARN", message, exception);

        public static void Error(string message, Exception exception = null) => Write("ERROR", message, exception);

        private static void Write(string level, string message, Exception exception)
        {
            try
            {
                var now = DateTime.Now;
                var text = new StringBuilder();
                text.Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ');
                text.Append(level.PadRight(5)).Append(" [KeePass] ");
                text.Append((message ?? string.Empty).Replace("\r", " ").Replace("\n", " "));
                if (exception != null)
                {
                    foreach (var line in exception.ToString().Split('\n'))
                    {
                        var trimmed = line.Trim();
                        if (trimmed.Length > 0)
                        {
                            text.Append(Environment.NewLine).Append("    ").Append(trimmed);
                        }
                    }
                }

                text.Append(Environment.NewLine);
                lock (Gate)
                {
                    Directory.CreateDirectory(Folder);
                    var file = Path.Combine(Folder, "keepass-bridge-" + now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
                    using (var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    {
                        writer.Write(text.ToString());
                    }
                }
            }
            catch (Exception)
            {
                // The journal never stops KeePass nor the bridge.
            }
        }
    }
}
