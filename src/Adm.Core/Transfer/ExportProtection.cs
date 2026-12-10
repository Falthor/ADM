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

    /// <summary>The key when <paramref name="password"/> is right, else null.</summary>
    public byte[]? Open(string password)
    {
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
        if (!value.StartsWith(Prefix, StringComparison.Ordinal))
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
