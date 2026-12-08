using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.Core.Psm;

/// <summary>Everything the embedded RDP client needs to open one PSM session.</summary>
public sealed record RdpSessionSettings
{
    public required string Server { get; init; }

    public int Port { get; init; } = 3389;

    public required string UserName { get; init; }

    public required string Password { get; init; }

    /// <summary>Alternate shell sent to the PSM (<c>psm /u … /a … /c …</c>); empty for a direct RDP session.</summary>
    public required string StartProgram { get; init; }

    public RdpOptions Options { get; init; } = new();

    /// <summary>
    /// Network Level Authentication (CredSSP). Off for the PSM, like RDM: the PSM checks the
    /// CyberArk login itself in the session, so Windows NLA on the PSM server refuses it
    /// ("Vos informations d'identification n'ont pas fonctionné"). On for direct RDP.
    /// </summary>
    public bool UseNla { get; init; } = true;

    /// <summary>
    /// Both PSM-RDP and PSM-SSH are RDP sessions to the PSM: for SSH the PSM runs the
    /// SSH client itself, selected by the connection component.
    /// </summary>
    public static RdpSessionSettings ForPsm(ResolvedConnection connection, PsmCredential credential)
    {
        if (!connection.IsValid || connection.Platform is null)
        {
            throw new InvalidOperationException(string.Join(Environment.NewLine, connection.Problems));
        }

        return new RdpSessionSettings
        {
            Server = connection.Platform.PsmHost,
            Port = connection.Platform.RdpPort,
            UserName = credential.UserName,
            Password = credential.Password,
            StartProgram = PsmCommandBuilder.BuildStartProgram(
                connection.Account, connection.TargetAddress, connection.Entry.ConnectionComponent),
            Options = connection.Options.Clone(),
            UseNla = false,
        };
    }

    /// <summary>Direct RDP to the server (no CyberArk): port 3389, no alternate shell.</summary>
    public static RdpSessionSettings ForDirect(ResolvedRdp connection, string userName, string password) => new()
    {
        Server = connection.Host,
        Port = RdpEntry.Port,
        UserName = userName,
        Password = password,
        StartProgram = string.Empty,
        Options = connection.Options.Clone(),
    };

    public override string ToString() => $"RdpSessionSettings {{ Server = {Server}:{Port}, UserName = {UserName}, StartProgram = {StartProgram} }}";
}
