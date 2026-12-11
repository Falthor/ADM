using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Adm.Core.Logging;
using Renci.SshNet;

namespace Adm.Core.Ssh;

/// <summary>
/// SSH steps in ADM's journal (category Connexion): ADM's own steps (key type and fingerprint,
/// algorithms, result) and, in Debug, SSH.NET's messages. Never a private key or a password.
/// </summary>
public static class SshLog
{
    private static readonly object Gate = new();
    private static bool _initialized;

    /// <summary>Routes SSH.NET's own messages (negotiation, authentication) into the journal, once.</summary>
    public static void Initialize()
    {
        lock (Gate)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;
        }

        try
        {
            SshNetLoggingConfiguration.InitializeLogging(new FileLoggerFactory());
        }
        catch (Exception ex)
        {
            AdmLog.Warn(LogCategory.Connection, "Messages SSH.NET indisponibles dans le journal.", ex);
        }
    }

    /// <summary>A technical SSH step (Debug).</summary>
    public static void Write(string line, Guid? entry = null, Guid? session = null) =>
        AdmLog.Debug(LogCategory.Connection, "SSH " + line, null, entry, session);

    /// <summary>Type, signature algorithms and SHA256 fingerprint of a key (public part only).</summary>
    public static string Describe(string format, PrivateKeyFile key)
    {
        var algorithms = key.HostKeyAlgorithms.Select(a => a.Name).ToList();
        var fingerprint = "-";
        if (key.HostKeyAlgorithms.FirstOrDefault() is { } first)
        {
            fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(first.Data)).TrimEnd('=');
        }

        return $"key {format}: {key.Key} {key.Key.KeyLength} bits, algorithms [{string.Join(", ", algorithms)}], {fingerprint}";
    }

    private sealed class FileLoggerFactory : ILoggerFactory
    {
        public void AddProvider(ILoggerProvider provider)
        {
        }

        public ILogger CreateLogger(string categoryName) => new FileLogger(categoryName);

        public void Dispose()
        {
        }
    }

    private sealed class FileLogger : ILogger
    {
        private readonly string _category;

        public FileLogger(string category) => _category = category.Replace("Renci.SshNet.", string.Empty, StringComparison.Ordinal);

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning || (logLevel >= LogLevel.Debug && AdmLog.IsDebug);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (exception is not null)
            {
                text += " | " + exception.GetType().Name + ": " + exception.Message;
            }

            var level = logLevel >= LogLevel.Error ? AdmLogLevel.Warn : AdmLogLevel.Debug;
            AdmLog.Write(level, LogCategory.Connection, $"SSH.NET {_category}: {text}");
        }
    }
}
