namespace Adm.Core.KeePass;

/// <summary>PSM login read from KeePass. Kept in memory only, never written by ADM.</summary>
public sealed record PsmCredential(string UserName, string Password)
{
    public override string ToString() => $"PsmCredential {{ UserName = {UserName} }}";
}
