using Adm.Core.Models;

namespace Adm.Core.Logging;

/// <summary>Words of the journal that describe without naming (no server, account or folder name).</summary>
public static class LogText
{
    /// <summary>"Windows (PSM-RDP)", "Linux (PSMP)", "vSphere (PSM-VSPHERE)", "RDP classique", "dossier".</summary>
    public static string KindOf(Entry? entry) => entry switch
    {
        ConnectionEntry { Protocol: ConnectionProtocol.Ssh } => "Linux (PSMP)",
        ConnectionEntry { Protocol: ConnectionProtocol.VSphere } => "vSphere (PSM-VSPHERE)",
        ConnectionEntry => "Windows (PSM-RDP)",
        RdpEntry => "RDP classique",
        FolderEntry => "dossier",
        null => "-",
        _ => entry.GetType().Name,
    };

    /// <summary>Type and message of an exception and of its inner ones, on one line.</summary>
    public static string Short(Exception exception)
    {
        var parts = new List<string>();
        for (var e = exception; e is not null && parts.Count < 4; e = e.InnerException)
        {
            parts.Add($"{e.GetType().Name}: {e.Message}");
        }

        return string.Join(" -> ", parts);
    }
}
