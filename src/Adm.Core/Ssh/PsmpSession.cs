using System.Text;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Renci.SshNet;
using Renci.SshNet.Common;

namespace Adm.Core.Ssh;

/// <summary>A prompt of the server during sign-in (keyboard-interactive), e.g. a reason or a code.</summary>
public sealed record SshPrompt(string Text, bool Echo);

/// <summary>The PSMP refused the MFA caching key (expired or revoked): ADM asks for a new one.</summary>
public sealed class SshKeyRefusedException : Exception
{
    public SshKeyRefusedException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>The PSMP accepted the key but stopped the sign-in with its own message (account not found, duplicate…).</summary>
public sealed class PsmpRefusedException : Exception
{
    public PsmpRefusedException(string message, Exception inner) : base(message, inner)
    {
    }
}

/// <summary>
/// One SSH session to a target through the PSMP: sign-in with the MFA caching key (plus the
/// server's prompts, if any), an interactive shell ("xterm-256color") whose bytes go to the terminal.
/// </summary>
public sealed class PsmpSession : IDisposable
{
    private readonly PsmpTarget _target;
    private readonly MfaSshKey _key;
    private SshClient? _client;
    private ShellStream? _shell;
    private bool _closed;
    private string? _serverMessage;

    public PsmpSession(PsmpTarget target, MfaSshKey key)
    {
        _target = target;
        _key = key;
    }

    /// <summary>Entry of the session, for the journal (entry=…).</summary>
    public Guid? LogEntryId { get; set; }

    /// <summary>Connection id of the tab, for the journal (session=…).</summary>
    public Guid? LogSessionId { get; set; }

    private void Debug(string line) => SshLog.Write(line, LogEntryId, LogSessionId);

    /// <summary>Server prompts (title, prompts) → answers; null = cancelled. Called on a background thread.</summary>
    public Func<string, IReadOnlyList<SshPrompt>, IReadOnlyList<string>?>? AnswerPrompts { get; set; }

    /// <summary>Host key check (host, SHA256 fingerprint) → trust. Called on a background thread. Null = trust.</summary>
    public Func<string, string, bool>? TrustHostKey { get; set; }

    private readonly object _outputLock = new();
    private readonly List<byte[]> _early = new();
    private Action<byte[]>? _output;

    /// <summary>
    /// Sends the bytes of the remote shell (UTF-8 terminal stream) to <paramref name="sink"/>, on a
    /// background thread, starting with what arrived before (the PSMP banner).
    /// </summary>
    public void ReadOutput(Action<byte[]> sink)
    {
        lock (_outputLock)
        {
            _early.ForEach(sink);
            _early.Clear();
            _output = sink;
        }
    }

    private void OnData(byte[] data)
    {
        lock (_outputLock)
        {
            if (_output is { } sink)
            {
                sink(data);
            }
            else
            {
                _early.Add(data);
            }
        }
    }

    /// <summary>The session ended (logout, network, server); null = normal end. Raised once.</summary>
    public event Action<string?>? Closed;

    public bool IsConnected => _client?.IsConnected == true && !_closed;

    /// <summary>The session already ended (before anyone listened to <see cref="Closed"/>), and why (null = normal end).</summary>
    public bool HasEnded => _closed;

    public string? EndError { get; private set; }

    public async Task ConnectAsync(uint columns, uint rows, CancellationToken cancel = default)
    {
        SshLog.Initialize();
        AdmLog.Info(LogCategory.Connection, $"Connexion SSH via le PSMP (port {_target.Port}), clé MFA [{string.Join(", ", _key.PrivateKeys.Keys)}], expire {_key.ExpiresAt?.ToString("u") ?? "(non indiqué)"}.", LogEntryId, LogSessionId);
        var keys = LoadKeys();
        var methods = new List<AuthenticationMethod> { new PrivateKeyAuthenticationMethod(_target.UserName, keys.ToArray()) };
        var interactive = new KeyboardInteractiveAuthenticationMethod(_target.UserName);
        interactive.AuthenticationPrompt += OnPrompt;
        methods.Add(interactive);

        var info = new ConnectionInfo(_target.Host, _target.Port, _target.UserName, methods.ToArray())
        {
            Timeout = TimeSpan.FromSeconds(30),
            Encoding = Encoding.UTF8,
        };
        info.AuthenticationBanner += (_, e) => Debug("server banner: " + e.BannerMessage.Trim());
        var client = new SshClient(info);
        client.HostKeyReceived += (_, e) => e.CanTrust = TrustHostKey?.Invoke(_target.Host, e.FingerPrintSHA256) ?? true;
        client.ErrorOccurred += (_, e) => End(e.Exception.Message);
        _client = client;
        try
        {
            await client.ConnectAsync(cancel).ConfigureAwait(false);
            var connection = client.ConnectionInfo;
            AdmLog.Info(LogCategory.Connection, "Session SSH ouverte.", LogEntryId, LogSessionId);
            Debug($"connected: server {connection.ServerVersion}, kex {connection.CurrentKeyExchangeAlgorithm}, host key {connection.CurrentHostKeyAlgorithm}, cipher {connection.CurrentServerEncryption}");
        }
        catch (SshAuthenticationException ex)
        {
            AdmLog.Warn(LogCategory.Connection, $"Authentification SSH refusée par le PSMP : {ex.Message} (serveur {client.ConnectionInfo.ServerVersion}){(_serverMessage is null ? string.Empty : ", message PSMP : " + _serverMessage)}.", null, LogEntryId, LogSessionId);
            if (_serverMessage is { } message)
            {
                // The key was accepted: the PSMP explains why it stops (no new key would help).
                throw new PsmpRefusedException(ExplainServerMessage(message, _target.UserName), ex);
            }

            throw new SshKeyRefusedException(Loc.F("Ssh_KeyRefused", ex.Message), ex);
        }

        var shell = client.CreateShellStream("xterm-256color", Math.Max(20u, columns), Math.Max(5u, rows), 0, 0, 64 * 1024);
        shell.DataReceived += (_, e) => OnData(e.Data);
        shell.Closed += (_, _) => End(null);
        shell.ErrorOccurred += (_, e) => End(e.Exception.Message);
        _shell = shell;
    }

    /// <summary>Keys typed in the terminal (already encoded by the terminal: arrows, Ctrl+C…).</summary>
    public void Send(string text)
    {
        if (_shell is { } shell && !_closed)
        {
            try
            {
                var bytes = Encoding.UTF8.GetBytes(text);
                shell.Write(bytes, 0, bytes.Length);
                shell.Flush();
            }
            catch (Exception ex) when (ex is SshException or ObjectDisposedException or IOException)
            {
                End(ex.Message);
            }
        }
    }

    public void Resize(uint columns, uint rows)
    {
        if (_shell is { } shell && !_closed && columns > 0 && rows > 0)
        {
            try
            {
                shell.ChangeWindowSize(columns, rows, 0, 0);
            }
            catch (Exception ex) when (ex is SshException or ObjectDisposedException)
            {
                // Closing.
            }
        }
    }

    private List<IPrivateKeySource> LoadKeys()
    {
        var keys = new List<IPrivateKeySource>();
        Exception? last = null;
        foreach (var (format, text) in _key.PrivateKeys)
        {
            try
            {
                var file = new PrivateKeyFile(new MemoryStream(Encoding.UTF8.GetBytes(text)));
                keys.Add(file);
                Debug(SshLog.Describe(format, file) + $", header \"{text.TrimStart().Split('\n')[0].Trim()}\"");
            }
            catch (Exception ex) when (ex is SshException or ArgumentException or InvalidOperationException or FormatException)
            {
                AdmLog.Warn(LogCategory.Security, $"Clé MFA au format {format} illisible : {ex.GetType().Name}: {ex.Message}", null, LogEntryId, LogSessionId);
                Debug($"key {format} unreadable: {ex.GetType().Name}: {ex.Message}");
                last = ex;
            }
        }

        if (keys.Count == 0)
        {
            throw new InvalidOperationException(Loc.F("Ssh_KeyUnreadable", last?.Message ?? "-"));
        }

        return keys;
    }

    private void OnPrompt(object? sender, AuthenticationPromptEventArgs e)
    {
        Debug($"keyboard-interactive: instruction \"{e.Instruction}\", {e.Prompts.Count} prompt(s): {string.Join(" | ", e.Prompts.Select(p => p.Request))}");
        if (e.Prompts.Count == 0 && !string.IsNullOrWhiteSpace(e.Instruction))
        {
            // No question: a message of the PSMP before it closes (e.g. "Failed to obtain account…").
            _serverMessage = e.Instruction.Trim();
            return;
        }

        var prompts = e.Prompts.Select(p => new SshPrompt(p.Request, p.IsEchoed)).ToList();
        var answers = AnswerPrompts?.Invoke(string.IsNullOrWhiteSpace(e.Instruction) ? e.Username : e.Instruction, prompts);
        var i = 0;
        foreach (var prompt in e.Prompts)
        {
            prompt.Response = answers is not null && i < answers.Count ? answers[i] : string.Empty;
            i++;
        }
    }

    /// <summary>
    /// Text shown in the tab for a PSMP message. "Too many password objects matching query" means two
    /// CyberArk accounts with the same user name and address: only the CyberArk team can fix it.
    /// </summary>
    public static string ExplainServerMessage(string message, string userName)
    {
        var account = userName.Split('@') is { Length: >= 2 } parts ? parts[1] : userName;
        return message.Contains("Too many password objects", StringComparison.OrdinalIgnoreCase)
            ? Loc.F("Ssh_DuplicateAccount", account, message)
            : Loc.F("Ssh_PsmpMessage", message);
    }

    private void End(string? error)
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        EndError = error;
        if (error is null)
        {
            AdmLog.Info(LogCategory.Connection, "Session SSH terminée.", LogEntryId, LogSessionId);
        }
        else
        {
            AdmLog.Error(LogCategory.Connection, "Session SSH interrompue : " + error, null, LogEntryId, LogSessionId);
        }
        Closed?.Invoke(error);
    }

    public void Dispose()
    {
        var wasOpen = !_closed;
        _closed = true;
        try
        {
            _shell?.Dispose();
            if (_client is { IsConnected: true } client)
            {
                client.Disconnect();
            }

            _client?.Dispose();
        }
        catch (Exception ex) when (ex is SshException or ObjectDisposedException or IOException or InvalidOperationException)
        {
            // Already gone.
        }

        _shell = null;
        _client = null;
        if (wasOpen)
        {
            Closed?.Invoke(null);
        }
    }
}
