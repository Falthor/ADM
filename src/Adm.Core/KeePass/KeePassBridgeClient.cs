using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Adm.Core.Localization;

namespace Adm.Core.KeePass;

public sealed class KeePassException : Exception
{
    public KeePassException(string message, Exception? inner = null)
        : base(message, inner)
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
        SendAsync($"{BridgeProtocol.Get} {uuidHex} {Language}", cancellation);

    public Task<BridgeEntry> SelectAsync(CancellationToken cancellation = default) =>
        SendAsync($"{BridgeProtocol.Select} {Language}", cancellation);

    public static BridgeEntry ParseResponse(string? line)
    {
        var parts = (line ?? string.Empty).Split(' ');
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

    private async Task<BridgeEntry> SendAsync(string request, CancellationToken cancellation)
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
            return ParseResponse(await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false));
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

    /// <summary>Usual KeePass 2 install locations.</summary>
    public static string FindKeePassExe()
    {
        var candidates = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        }
        .Where(d => !string.IsNullOrEmpty(d))
        .Select(d => Path.Combine(d, "KeePass Password Safe 2", "KeePass.exe"));

        return candidates.FirstOrDefault(File.Exists) ?? string.Empty;
    }
}
