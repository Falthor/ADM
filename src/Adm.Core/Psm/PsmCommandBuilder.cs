namespace Adm.Core.Psm;

/// <summary>Builds the strings CyberArk PSM expects to open a session on a target.</summary>
public static class PsmCommandBuilder
{
    /// <summary>
    /// Alternate shell sent in the RDP connection to the PSM:
    /// <c>psm /u &lt;account&gt; /a &lt;address&gt; /c &lt;component&gt;</c>.
    /// </summary>
    public static string BuildStartProgram(string account, string address, string component)
    {
        Require(account, "compte de support");
        Require(address, "adresse cible");
        Require(component, "composant de connexion");

        return $"psm /u {Quote(account)} /a {Quote(address)} /c {Quote(component)}";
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
