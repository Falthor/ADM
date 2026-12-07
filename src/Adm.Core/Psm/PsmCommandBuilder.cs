using Adm.Core.Models;

namespace Adm.Core.Psm;

/// <summary>Builds the strings CyberArk PSM expects to open a session on a target.</summary>
public static class PsmCommandBuilder
{
    /// <summary>
    /// Alternate shell / start program sent in the RDP connection to the PSM:
    /// <c>psm /u &lt;account&gt; /a &lt;address&gt; /c &lt;component&gt;</c>.
    /// </summary>
    public static string BuildRdpStartProgram(PsmConnectionEntry connection)
    {
        Require(connection.TargetAccount, "compte cible");
        Require(connection.TargetAddress, "adresse cible");

        return $"psm /u {Quote(connection.TargetAccount)} /a {Quote(connection.TargetAddress)} /c {Quote(connection.EffectiveConnectionComponent)}";
    }

    /// <summary>
    /// SSH login for PSM for SSH (PSMP): <c>&lt;vaultUser&gt;@&lt;targetAccount&gt;@&lt;targetAddress&gt;</c>.
    /// </summary>
    public static string BuildPsmpUsername(string vaultUser, PsmConnectionEntry connection)
    {
        Require(vaultUser, "utilisateur CyberArk");
        Require(connection.TargetAccount, "compte cible");
        Require(connection.TargetAddress, "adresse cible");

        return $"{vaultUser}@{connection.TargetAccount}@{connection.TargetAddress}";
    }

    private static string Quote(string value) =>
        value.Contains(' ') ? $"\"{value}\"" : value;

    private static void Require(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"Le champ « {label} » est obligatoire.");
        }
    }
}
