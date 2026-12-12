using System.Security.Cryptography;
using System.Text;

namespace Adm.Core.Transfer;

/// <summary>
/// Passwords of an ADM export, protected by a password chosen at export time (AES-256-GCM,
/// key from PBKDF2-SHA256). DPAPI cannot be used: it only opens for the same Windows user.
/// </summary>
public sealed class ExportProtection
{
    public const string Prefix = "adm-export:";
    /// <summary>PBKDF2 rounds of new exports; written in the file, so it can be raised later.</summary>
    public const int CurrentIterations = 200_000;
    private const string CheckText = "ADM";

    /// <summary>Bounds accepted at import: a forged file cannot ask for endless PBKDF2 work, nor a weak key.</summary>
    public const int MinIterations = 100_000;
    public const int MaxIterations = 1_000_000;

    /// <summary>Longest encrypted value accepted at import (a password, base64 with nonce and tag).</summary>
    public const int MaxEncryptedLength = 4096;

    public string Salt { get; set; } = string.Empty;

    /// <summary>PBKDF2 rounds used for this file (0 in exports made before it was written: 200 000).</summary>
    public int Iterations { get; set; }

    /// <summary>"ADM" encrypted with the key, to tell a wrong password at import.</summary>
    public string Check { get; set; } = string.Empty;

    public static (ExportProtection Protection, byte[] Key) Create(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var key = DeriveKey(password, salt, CurrentIterations);
        var protection = new ExportProtection { Salt = Convert.ToBase64String(salt), Iterations = CurrentIterations };
        protection.Check = Encrypt(CheckText, key);
        return (protection, key);
    }

    /// <summary>
    /// Settings a file may hold: rounds 0 (older exports, 200 000) or within the bounds, a 16-byte
    /// salt, a check value of normal size.
    /// </summary>
    public bool IsWellFormed()
    {
        if (Iterations != 0 && Iterations is < MinIterations or > MaxIterations)
        {
            return false;
        }

        if (string.IsNullOrEmpty(Check) || Check.Length > MaxEncryptedLength || string.IsNullOrEmpty(Salt) || Salt.Length > 64)
        {
            return false;
        }

        try
        {
            return Convert.FromBase64String(Salt).Length == 16;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>The key when <paramref name="password"/> is right, else null (also for a file with settings out of bounds).</summary>
    public byte[]? Open(string password)
    {
        if (!IsWellFormed())
        {
            return null;
        }

        try
        {
            var key = DeriveKey(password, Convert.FromBase64String(Salt), Iterations > 0 ? Iterations : 200_000);
            return Decrypt(Check, key) == CheckText ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public static string Encrypt(string text, byte[] key)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(text);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(key, 16))
        {
            aes.Encrypt(nonce, plain, cipher, tag);
        }

        return Prefix + Convert.ToBase64String(nonce.Concat(cipher).Concat(tag).ToArray());
    }

    /// <summary>The text, or null when the key is wrong or the value damaged.</summary>
    public static string? Decrypt(string value, byte[] key)
    {
        if (!value.StartsWith(Prefix, StringComparison.Ordinal) || value.Length > MaxEncryptedLength)
        {
            return null;
        }

        try
        {
            var data = Convert.FromBase64String(value[Prefix.Length..]);
            if (data.Length < 28)
            {
                return null;
            }

            var nonce = data[..12];
            var tag = data[^16..];
            var cipher = data[12..^16];
            var plain = new byte[cipher.Length];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }

    private static byte[] DeriveKey(string password, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, 32);
}
