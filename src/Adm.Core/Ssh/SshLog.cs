using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Renci.SshNet;

namespace Adm.Core.Ssh;

/// <summary>
/// Diagnostic journal of the SSH connections in %LOCALAPPDATA%\ADM\ssh.log: ADM's own steps (key type
/// and fingerprint, server, algorithms, result) and SSH.NET's debug messages. Never a private key or a
/// password. Kept under 1 MB (the old file becomes ssh.old.log).
/// </summary>
public static class SshLog
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static string File => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ADM", "ssh.log");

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
            Write("SSH.NET logging unavailable: " + ex.Message);
        }
    }

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                var file = File;
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                if (System.IO.File.Exists(file) && new FileInfo(file).Length > 1_000_000)
                {
                    System.IO.File.Copy(file, Path.Combine(Path.GetDirectoryName(file)!, "ssh.old.log"), overwrite: true);
                    System.IO.File.Delete(file);
                }

                System.IO.File.AppendAllText(file, $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff} {line}{Environment.NewLine}", Encoding.UTF8);
            }
        }
        catch (Exception)
        {
            // A journal must never break a connection.
        }
    }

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

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            if (exception is not null)
            {
                text += " | " + exception.GetType().Name + ": " + exception.Message;
            }

            Write($"[{logLevel} {_category}] {text}");
        }
    }
}
