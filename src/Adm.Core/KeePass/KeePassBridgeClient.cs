using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Adm.Core.Localization;

namespace Adm.Core.KeePass;

public class KeePassException : Exception
{
    public KeePassException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>The user cancelled in KeePass: the action stops, with no error message.</summary>
public sealed class KeePassCancelledException : KeePassException
{
    public KeePassCancelledException()
        : base("Cancelled")
    {
    }
}

/// <summary>An entry returned by the KeePass plugin.</summary>
public sealed record BridgeEntry(PsmCredential Credential, string UuidHex, string Path);

/// <summary>
/// Talks to the AdmKeePassBridge plugin running inside the user's KeePass.
/// Starts KeePass on the user's .kdbx when it is not running; KeePass then asks
/// the master password itself.
/// </summary>
public sealed class KeePassBridgeClient
{
    private readonly string _keePassExe;
    private readonly string _kdbxPath;
    private readonly string _pipeName;

    public KeePassBridgeClient(string keePassExe, string kdbxPath, string? pipeName = null)
    {
        _keePassExe = keePassExe;
        _kdbxPath = kdbxPath;
        _pipeName = pipeName ?? BridgeProtocol.PipeName(
            Environment.UserDomainName, Environment.UserName, Process.GetCurrentProcess().SessionId);
    }

    /// <summary>How long to wait for KeePass to start and load the plugin.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>How long the user has to unlock KeePass or pick an entry.</summary>
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromMinutes(4);

    /// <summary>Language the plugin answers in ("fr" or "en"): ADM's interface language.</summary>
    public string Language { get; init; } = Loc.Culture.TwoLetterISOLanguageName == Loc.English ? Loc.English : Loc.French;

    public Task<BridgeEntry> GetAsync(string uuidHex, CancellationToken cancellation = default) =>
        SendAsync($"{BridgeProtocol.Get} {uuidHex}{DatabaseToken} {Language}", cancellation);

    public Task<BridgeEntry> SelectAsync(CancellationToken cancellation = default) =>
        SendAsync($"{BridgeProtocol.Select}{DatabaseToken} {Language}", cancellation);

    /// <summary>Groups and entries of the base (titles and logins, never passwords).</summary>
    public async Task<KeePassTree> ListAsync(CancellationToken cancellation = default) =>
        ParseListResponse(await SendRawAsync($"{BridgeProtocol.List}{DatabaseToken} {Language}", cancellation).ConfigureAwait(false));

    /// <summary>" @base64(path)": the plugin opens (unlocks) this base and answers from it.</summary>
    private string DatabaseToken => string.IsNullOrWhiteSpace(_kdbxPath) ? string.Empty : " " + BridgeProtocol.DatabaseToken(_kdbxPath);

    public static KeePassTree ParseListResponse(string? line)
    {
        var parts = (line ?? string.Empty).Split(' ');
        if (parts[0] == BridgeProtocol.Cancelled)
        {
            throw new KeePassCancelledException();
        }

        try
        {
            if (parts[0] == BridgeProtocol.List && parts.Length == 2)
            {
                return KeePassTree.FromRecords(BridgeProtocol.DecodeList(parts[1]));
            }

            if (parts[0] == BridgeProtocol.Error && parts.Length == 2)
            {
                throw new KeePassException(BridgeProtocol.Decode(parts[1]));
            }

            if (parts[0] == BridgeProtocol.Error || line is null)
            {
                throw new KeePassException(Loc.T("KeePass_UnexpectedReply"));
            }
        }
        catch (FormatException)
        {
            throw new KeePassException(Loc.T("KeePass_UnexpectedReply"));
        }

        // An older plugin answers "unknown request" with ERR, handled above.
        throw new KeePassException(Loc.T("KeePass_UnexpectedReply"));
    }

    public static BridgeEntry ParseResponse(string? line)
    {
        var parts = (line ?? string.Empty).Split(' ');
        if (parts[0] == BridgeProtocol.Cancelled)
        {
            throw new KeePassCancelledException();
        }

        try
        {
            if (parts[0] == BridgeProtocol.Ok && parts.Length == 5)
            {
                return new BridgeEntry(
                    new PsmCredential(BridgeProtocol.Decode(parts[1]), BridgeProtocol.Decode(parts[2])),
                    parts[3],
                    BridgeProtocol.Decode(parts[4]));
            }

            if (parts[0] == BridgeProtocol.Error && parts.Length == 2)
            {
                throw new KeePassException(BridgeProtocol.Decode(parts[1]));
            }
        }
        catch (FormatException)
        {
        }

        throw new KeePassException(Loc.T("KeePass_UnexpectedReply"));
    }

    private async Task<BridgeEntry> SendAsync(string request, CancellationToken cancellation) =>
        ParseResponse(await SendRawAsync(request, cancellation).ConfigureAwait(false));

    private async Task<string?> SendRawAsync(string request, CancellationToken cancellation)
    {
        using var pipe = await ConnectAsync(cancellation).ConfigureAwait(false);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(ResponseTimeout);

        var encoding = new UTF8Encoding(false);
        await using var writer = new StreamWriter(pipe, encoding, leaveOpen: true) { NewLine = "\n" };
        using var reader = new StreamReader(pipe, encoding, leaveOpen: true);

        await writer.WriteLineAsync(request.AsMemory(), timeout.Token).ConfigureAwait(false);
        await writer.FlushAsync(timeout.Token).ConfigureAwait(false);

        try
        {
            return await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new KeePassException(Loc.T("KeePass_Timeout"));
        }
    }

    private async Task<NamedPipeClientStream> ConnectAsync(CancellationToken cancellation)
    {
        var pipe = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            try
            {
                await pipe.ConnectAsync(1000, cancellation).ConfigureAwait(false);
                return pipe;
            }
            catch (TimeoutException)
            {
            }

            StartKeePass();
            try
            {
                await pipe.ConnectAsync((int)StartTimeout.TotalMilliseconds, cancellation).ConfigureAwait(false);
                return pipe;
            }
            catch (TimeoutException ex)
            {
                throw new KeePassException(
                    Loc.T("KeePass_NoPlugin"), ex);
            }
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private void StartKeePass()
    {
        if (string.IsNullOrWhiteSpace(_keePassExe) || !File.Exists(_keePassExe))
        {
            throw new KeePassException(Loc.T("KeePass_ExeNotFound"));
        }

        var start = new ProcessStartInfo(_keePassExe) { UseShellExecute = false };
        if (!string.IsNullOrWhiteSpace(_kdbxPath))
        {
            start.ArgumentList.Add(_kdbxPath);
        }

        Process.Start(start)?.Dispose();
    }

    /// <summary>KeePass.exe found on this computer, or "" (see <see cref="KeePassLocator"/>).</summary>
    public static string FindKeePassExe() => KeePassLocator.FindExe();
}
