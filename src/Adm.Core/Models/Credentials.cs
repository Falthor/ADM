namespace Adm.Core.Models;

/// <summary>Where a direct RDP entry takes its login (like RDM's "Credentials" field).</summary>
public enum CredentialMode
{
    /// <summary>From the closest folder that defines credentials.</summary>
    Inherited,

    /// <summary>Login and password stored in the entry (password encrypted for the Windows user).</summary>
    LoginPassword,

    /// <summary>The user's personal credentials (Settings).</summary>
    Personal,

    /// <summary>A KeePass entry, read through the plugin when connecting.</summary>
    KeePass,
}

/// <summary>Credentials of an RDP entry or a folder.</summary>
public sealed class CredentialSettings
{
    public CredentialMode Mode { get; set; } = CredentialMode.Inherited;

    /// <summary>Login ("DOMAIN\user" or "user@domain"); may contain $VARIABLES$.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>Password encrypted with DPAPI for the current Windows user ("dpapi:..."); empty = none.</summary>
    public string ProtectedPassword { get; set; } = string.Empty;

    /// <summary>Identifiants (Paramètres &gt; KeePass) when <see cref="Mode"/> is <see cref="CredentialMode.KeePass"/>.</summary>
    public string? KeePassCredentialId { get; set; }

    /// <summary>Earlier builds: KeePass entry of the single base; moved into Identifiants at start-up.</summary>
    public KeePassEntryRef? KeePassEntry { get; set; }

    /// <summary>KeePass mode with Identifiants chosen (or an entry not yet moved).</summary>
    public bool HasKeePassChoice => KeePassCredentialId is not null || KeePassEntry is not null;

    public CredentialSettings Clone() => new()
    {
        Mode = Mode,
        UserName = UserName,
        ProtectedPassword = ProtectedPassword,
        KeePassCredentialId = KeePassCredentialId,
        KeePassEntry = KeePassEntry,
    };
}

/// <summary>The user's own login, used by entries set to "Mes identifiants".</summary>
public sealed class PersonalCredentials
{
    public string UserName { get; set; } = string.Empty;

    /// <summary>DPAPI-encrypted password ("dpapi:..."); empty = none.</summary>
    public string ProtectedPassword { get; set; } = string.Empty;

    public PersonalCredentials Clone() => new() { UserName = UserName, ProtectedPassword = ProtectedPassword };
}

/// <summary>A direct RDP connection (outside CyberArk). The port is always 3389.</summary>
public sealed class RdpEntry : SessionEntry
{
    public const int Port = 3389;

    /// <summary>Server name or FQDN; may contain $VARIABLES$.</summary>
    public string Host { get; set; } = string.Empty;

    public CredentialSettings Credentials { get; set; } = new();
}

/// <summary>An entry that opens a session tab: a CyberArk PSM connection or a direct RDP one.</summary>
public abstract class SessionEntry : Entry
{
    /// <summary>RDP options of this entry; null = inherit the folder's default RDP settings.</summary>
    public RdpOptions? Options { get; set; }

    /// <summary>Icon color as #RRGGBB; empty = the default color of the entry type.</summary>
    public string IconColor { get; set; } = string.Empty;
}
