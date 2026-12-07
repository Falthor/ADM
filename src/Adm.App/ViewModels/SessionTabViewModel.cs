using Adm.Core.Models;
using Adm.Core.Psm;

namespace Adm.App.ViewModels;

/// <summary>
/// One open session tab. The embedded RDP / SSH clients come in the next steps;
/// for now the tab shows exactly what would be sent to the PSM.
/// </summary>
public sealed class SessionTabViewModel : ObservableObject
{
    public SessionTabViewModel(PsmConnectionEntry connection, PsmServerEntry psm)
    {
        Connection = connection;
        Psm = psm;
    }

    public PsmConnectionEntry Connection { get; }

    public PsmServerEntry Psm { get; }

    public string Title => Connection.Name;

    public string Summary => Connection.Protocol == ConnectionProtocol.Rdp
        ? $"RDP vers {Psm.Host}:{Psm.RdpPort}\nProgramme de démarrage : {PsmCommandBuilder.BuildRdpStartProgram(Connection)}"
        : $"SSH vers {Psm.EffectiveSshHost}:{Psm.SshPort}\nIdentifiant : {PsmCommandBuilder.BuildPsmpUsername("<utilisateur KeePass>", Connection)}";
}
