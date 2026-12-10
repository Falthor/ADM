using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace Adm.App.Infrastructure;

/// <summary>
/// Passwords kept in the ADM file are encrypted with DPAPI for the current Windows user:
/// only the same user, on the same profile (roaming profiles included), can read them.
/// </summary>
public static class Secrets
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ADM.Credentials.v1");

    public static string Protect(string? password)
    {
        if (string.IsNullOrEmpty(password))
        {
            return string.Empty;
        }

        var data = ProtectedData.Protect(Encoding.UTF8.GetBytes(password), Entropy, DataProtectionScope.CurrentUser);
        return Prefix + Convert.ToBase64String(data);
    }

    /// <summary>The password, empty when none, or null when it cannot be decrypted (another user or profile).</summary>
    public static string? Unprotect(string? protectedPassword)
    {
        if (string.IsNullOrEmpty(protectedPassword))
        {
            return string.Empty;
        }

        if (!protectedPassword.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedPassword[Prefix.Length..]), Entropy, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(data);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }

    private static readonly byte[] KeeperEntropy = Encoding.UTF8.GetBytes("ADM.Keeper.v1");

    /// <summary>Keeper device key file: encrypted for the current Windows user.</summary>
    public static byte[] ProtectBytes(byte[] data) =>
        ProtectedData.Protect(data, KeeperEntropy, DataProtectionScope.CurrentUser);

    /// <summary>Null when it cannot be decrypted (another user or profile): the device is approved again.</summary>
    public static byte[]? UnprotectBytes(byte[] data)
    {
        try
        {
            return ProtectedData.Unprotect(data, KeeperEntropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>Copies a secret and clears the clipboard 30 seconds later if it still holds it.</summary>
public static class SecretClipboard
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);

    private static DispatcherTimer? _timer;

    /// <summary>Raised after a secret was copied (windows show when the clipboard will be cleared).</summary>
    public static event EventHandler? Copied;

    /// <summary>When the last copied secret will be cleared.</summary>
    public static DateTime ClearsAt { get; private set; }

    public static void Copy(string secret)
    {
        try
        {
            // Kept out of the Windows clipboard history (Win+V) and of cloud clipboard sync.
            var data = new DataObject();
            data.SetText(secret);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", new System.IO.MemoryStream(new byte[4]));
            data.SetData("CanIncludeInClipboardHistory", new System.IO.MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", new System.IO.MemoryStream(new byte[4]));
            Clipboard.SetDataObject(data, copy: true);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return;
        }

        _timer?.Stop();
        _timer = new DispatcherTimer { Interval = Lifetime };
        var attempts = 0;
        _timer.Tick += (_, _) =>
        {
            try
            {
                if (Clipboard.ContainsText() && Clipboard.GetText() == secret)
                {
                    Clipboard.Clear();
                }

                _timer?.Stop();
            }
            catch (System.Runtime.InteropServices.COMException)
            {
                // Clipboard busy (another program has it open): try again every half second, for 10 s.
                if (++attempts >= 20)
                {
                    _timer?.Stop();
                }
                else if (_timer is { } timer)
                {
                    timer.Interval = TimeSpan.FromMilliseconds(500);
                }
            }
        };
        _timer.Start();
        ClearsAt = DateTime.Now + Lifetime;
        Copied?.Invoke(null, EventArgs.Empty);
    }
}
