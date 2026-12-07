namespace Adm.Core.Models;

public sealed class UserSettings
{
    /// <summary>Path of the user's own KeePass (.kdbx) file holding the PSM credentials.</summary>
    public string KeePassPath { get; set; } = string.Empty;

    /// <summary>KeePass.exe, started on <see cref="KeePassPath"/> when not running. Empty = usual install folder.</summary>
    public string KeePassExePath { get; set; } = string.Empty;

    /// <summary>Overrides the default entries file location when set.</summary>
    public string EntriesPath { get; set; } = string.Empty;
}
