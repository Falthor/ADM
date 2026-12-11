using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using Adm.Core.KeePass;
using KeePass.Plugins;
using KeePassLib;
using KeePassLib.Serialization;
using KeePassLib.Utility;

namespace AdmKeePassBridge
{
    /// <summary>Runs on KeePass's UI thread.</summary>
    internal sealed class EntryService
    {
        private readonly IPluginHost _host;

        public EntryService(IPluginHost host)
        {
            _host = host;
        }

        public string Get(string uuidHex, string databasePath)
        {
            PwUuid uuid;
            try
            {
                uuid = new PwUuid(HexToBytes(uuidHex));
            }
            catch (Exception ex)
            {
                PluginLog.Warn("Identifiant d'entrée KeePass invalide reçu d'ADM.", ex);
                return BridgeProtocol.ErrorResponse(Texts.T("InvalidId"));
            }

            // The asked base first, then any open one (same file reached by another path).
            foreach (var database in OpenDatabases(databasePath).Concat(OpenDatabases()))
            {
                var entry = database.RootGroup.FindEntry(uuid, true);
                if (entry != null)
                {
                    return Ok(database, entry);
                }
            }

            PluginLog.Warn($"Entrée KeePass {uuidHex} introuvable dans les bases ouvertes.");
            return BridgeProtocol.ErrorResponse(Texts.T("NotFound"));
        }

        public string Select(string databasePath)
        {
            var choices = DatabasesFor(databasePath)
                .SelectMany(db => db.RootGroup.GetEntries(true).Select(e => new EntryChoice(db, e, BuildPath(db, e))))
                .OrderBy(c => c.Path, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            using (var form = new SelectEntryForm(choices))
            {
                if (form.ShowDialog(_host.MainWindow) != DialogResult.OK || form.Selected == null)
                {
                    return BridgeProtocol.Cancelled;
                }

                return Ok(form.Selected.Database, form.Selected.Entry);
            }
        }

        /// <summary>
        /// Tree of the open databases for ADM's own picker: group names, entry titles and logins.
        /// Never a password; the recycle bin is left out.
        /// </summary>
        public string List(string databasePath)
        {
            var records = new List<string[]>();
            foreach (var database in DatabasesFor(databasePath))
            {
                var root = database.RootGroup;
                var name = UrlUtil.StripExtension(UrlUtil.GetFileName(database.IOConnectionInfo.Path));
                records.Add(new[] { BridgeProtocol.GroupRecord, root.Uuid.ToHexString(), string.Empty, string.IsNullOrEmpty(name) ? root.Name : name });
                AddGroup(database, root, records);
            }

            return BridgeProtocol.ListResponse(records);
        }

        private static void AddGroup(PwDatabase database, PwGroup group, List<string[]> records)
        {
            foreach (var entry in group.Entries)
            {
                records.Add(new[]
                {
                    BridgeProtocol.EntryRecord,
                    entry.Uuid.ToHexString(),
                    group.Uuid.ToHexString(),
                    entry.Strings.ReadSafe(PwDefs.TitleField),
                    entry.Strings.ReadSafe(PwDefs.UserNameField),
                });
            }

            foreach (var child in group.Groups)
            {
                if (database.RecycleBinEnabled && child.Uuid.Equals(database.RecycleBinUuid))
                {
                    continue;
                }

                records.Add(new[] { BridgeProtocol.GroupRecord, child.Uuid.ToHexString(), group.Uuid.ToHexString(), child.Name });
                AddGroup(database, child, records);
            }
        }

        public bool IsUnlocked => OpenDatabases().Any();

        private IEnumerable<PwDatabase> OpenDatabases() =>
            _host.MainWindow.DocumentManager.GetOpenDatabases().Where(db => db.IsOpen);

        /// <summary>Open databases of that file (none when <paramref name="path"/> is empty).</summary>
        private IEnumerable<PwDatabase> OpenDatabases(string path) =>
            string.IsNullOrEmpty(path) ? Enumerable.Empty<PwDatabase>()
                : OpenDatabases().Where(db => db.IOConnectionInfo != null && SamePath(db.IOConnectionInfo.Path, path));

        /// <summary>The asked base when it is open, else every open one (older ADM: no base given).</summary>
        private IEnumerable<PwDatabase> DatabasesFor(string path)
        {
            var asked = OpenDatabases(path).ToList();
            return asked.Count > 0 ? asked : OpenDatabases();
        }

        internal static bool SamePath(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
            {
                return false;
            }

            return string.Equals(Normalize(a), Normalize(b), StringComparison.OrdinalIgnoreCase);
        }

        private static string Normalize(string path)
        {
            path = path.Trim().Trim('"').Replace('/', '\\');
            try
            {
                path = System.IO.Path.GetFullPath(path);
            }
            catch (Exception)
            {
                // Not a file path (URL): compared as typed.
            }

            return path.TrimEnd('\\');
        }

        /// <summary>
        /// Brings KeePass forward and, when <paramref name="prompt"/> is set and no KeePass
        /// dialog (such as the startup master password prompt) is open, asks KeePass to
        /// unlock. KeePass shows its own prompt: ADM never sees the master password.
        /// </summary>
        public UnlockState CheckUnlock(bool prompt, string databasePath)
        {
            if (!string.IsNullOrEmpty(databasePath))
            {
                return CheckUnlockBase(prompt, databasePath);
            }

            if (IsUnlocked)
            {
                return UnlockState.Unlocked;
            }

            if (KeePass.UI.GlobalWindowManager.WindowCount > 0)
            {
                return UnlockState.DialogOpen;
            }

            if (!prompt)
            {
                return UnlockState.Locked;
            }

            var mainWindow = _host.MainWindow;
            mainWindow.EnsureVisibleForegroundWindow(true, true);
            var locked = mainWindow.DocumentManager.Documents.FirstOrDefault(d => d.LockedIoc != null && !string.IsNullOrEmpty(d.LockedIoc.Path));
            if (locked != null)
            {
                mainWindow.MakeDocumentActive(locked);
                mainWindow.OpenDatabase(locked.LockedIoc, null, false);
            }
            else
            {
                // Never show KeePass's generic open / "Open from URL" dialog:
                // only reopen the last used database, otherwise stay locked.
                var last = KeePass.Program.Config.Application.LastUsedFile;
                if (last == null || string.IsNullOrEmpty(last.Path))
                {
                    return UnlockState.Locked;
                }

                mainWindow.OpenDatabase(last, null, false);
            }

            return IsUnlocked ? UnlockState.Unlocked : UnlockState.Locked;
        }

        /// <summary>
        /// One base asked by ADM: unlocked when that file is open; else KeePass reopens it (locked
        /// document) or opens it, with its own master password prompt.
        /// </summary>
        private UnlockState CheckUnlockBase(bool prompt, string databasePath)
        {
            if (OpenDatabases(databasePath).Any())
            {
                return UnlockState.Unlocked;
            }

            if (KeePass.UI.GlobalWindowManager.WindowCount > 0)
            {
                return UnlockState.DialogOpen;
            }

            if (!prompt)
            {
                return UnlockState.Locked;
            }

            var mainWindow = _host.MainWindow;
            mainWindow.EnsureVisibleForegroundWindow(true, true);
            var locked = mainWindow.DocumentManager.Documents.FirstOrDefault(d => d.LockedIoc != null && SamePath(d.LockedIoc.Path, databasePath));
            if (locked != null)
            {
                mainWindow.MakeDocumentActive(locked);
                mainWindow.OpenDatabase(locked.LockedIoc, null, false);
            }
            else
            {
                mainWindow.OpenDatabase(IOConnectionInfo.FromPath(databasePath), null, false);
            }

            return OpenDatabases(databasePath).Any() ? UnlockState.Unlocked : UnlockState.Locked;
        }

        private static string Ok(PwDatabase database, PwEntry entry) =>
            BridgeProtocol.OkResponse(
                entry.Strings.ReadSafe(PwDefs.UserNameField),
                entry.Strings.ReadSafe(PwDefs.PasswordField),
                entry.Uuid.ToHexString(),
                BuildPath(database, entry));

        private static string BuildPath(PwDatabase database, PwEntry entry)
        {
            var names = new List<string> { entry.Strings.ReadSafe(PwDefs.TitleField) };
            for (var group = entry.ParentGroup; group != null && group != database.RootGroup; group = group.ParentGroup)
            {
                names.Insert(0, group.Name);
            }

            return string.Join("\\", names);
        }

        private static byte[] HexToBytes(string hex)
        {
            if (hex.Length != 32)
            {
                throw new FormatException();
            }

            var bytes = new byte[16];
            for (var i = 0; i < 16; i++)
            {
                bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            }

            return bytes;
        }
    }

    internal enum UnlockState
    {
        Unlocked,
        DialogOpen,
        Locked,
    }

    internal sealed class EntryChoice
    {
        public EntryChoice(PwDatabase database, PwEntry entry, string path)
        {
            Database = database;
            Entry = entry;
            Path = path;
        }

        public PwDatabase Database { get; }

        public PwEntry Entry { get; }

        public string Path { get; }

        public override string ToString() => Path;
    }
}
