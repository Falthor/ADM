using Adm.Core.Models;

namespace Adm.Core.Ssh;

/// <summary>
/// What the PSM SSH proxy (PSMP) expects: the SSH user "login@compte#adresse@serveur" on the PSMP
/// host. Same order as the PuTTY strings used by the Linux teams.
/// </summary>
public sealed record PsmpTarget(string Host, int Port, string UserName)
{
    public static PsmpTarget For(ResolvedConnection connection, string psmLogin)
    {
        if (!connection.UsesPsmp)
        {
            throw new InvalidOperationException("Not a PSMP connection.");
        }

        var platform = connection.Platform!;
        return new PsmpTarget(platform.PsmpHost.Trim(), platform.SshPort > 0 ? platform.SshPort : 22, UserOf(psmLogin, connection.Account, connection.TargetAddress));
    }

    /// <summary>"compte#adresse": one '#', something on each side, no space and no '@'.</summary>
    public static bool IsValidAccount(string account) =>
        System.Text.RegularExpressions.Regex.IsMatch(account.Trim(), @"^[^\s#@]+#[^\s#@]+$");

    /// <summary>"U12345-ADM@lin_ops#012345_P@srv01.corp.example".</summary>
    public static string UserOf(string psmLogin, string account, string target) =>
        $"{psmLogin.Trim()}@{account.Trim()}@{target.Trim()}";

    /// <summary>Line shown in forms and tabs: "login@compte#adresse@serveur@psmp".</summary>
    public string Display => $"{UserName}@{Host}";
}
