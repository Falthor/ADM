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

    /// <summary>Alternate shell sent to the PSM (<c>psm /u … /a … /c …</c>).</summary>
    public required string StartProgram { get; init; }

    public bool RedirectClipboard { get; init; } = true;

    public bool RedirectDrives { get; init; } = true;

    public bool RedirectPrinters { get; init; } = true;

    public bool RedirectSmartCards { get; init; } = true;

    public bool UseMultimon { get; init; }

    /// <summary>
    /// Both PSM-RDP and PSM-SSH are RDP sessions to the PSM: for SSH the PSM runs the
    /// SSH client itself, selected by the connection component.
    /// </summary>
    public static RdpSessionSettings ForPsm(PsmConnectionEntry connection, PsmServerEntry psm, PsmCredential credential) =>
        new()
        {
            Server = psm.Host,
            Port = psm.RdpPort,
            UserName = credential.UserName,
            Password = credential.Password,
            StartProgram = PsmCommandBuilder.BuildRdpStartProgram(connection),
        };

    public override string ToString() => $"RdpSessionSettings {{ Server = {Server}:{Port}, UserName = {UserName}, StartProgram = {StartProgram} }}";
}
