using Adm.Core.Localization;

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
        Require(account, Loc.T("Psm_Account"));
        Require(address, Loc.T("Psm_Address"));
        Require(component, Loc.T("Psm_Component"));

        return $"psm /u {Quote(account)} /a {Quote(address)} /c {Quote(component)}";
    }

    private static string Quote(string value) =>
        value.Contains(' ') ? $"\"{value}\"" : value;

    private static void Require(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException(Loc.F("Error_FieldRequired", label));
        }
    }
}
