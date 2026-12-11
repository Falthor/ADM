using System.Runtime.InteropServices;
using System.Text;

namespace Adm.App.Infrastructure;

/// <summary>Name of the Windows user, for the greeting and the avatar.</summary>
public static class UserIdentity
{
    private static string? _displayName;

    /// <summary>Display name from the domain ("Jean Dupont"), else the login.</summary>
    public static string DisplayName => _displayName ??= Read();

    /// <summary>Two letters for the avatar: "JD".</summary>
    public static string Initials
    {
        get
        {
            var words = DisplayName.Split(new[] { ' ', '.', '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            var letters = words.Length >= 2
                ? $"{words[0][0]}{words[^1][0]}"
                : DisplayName.Length >= 2 ? DisplayName[..2] : DisplayName;
            return letters.ToUpperInvariant();
        }
    }

    private static string? _upn;

    /// <summary>
    /// Windows account as "jdupont@corp.example" (user principal name), empty off-domain. Used as
    /// the Keeper e-mail: Keeper starts the sign-in by e-mail to find the company SSO.
    /// </summary>
    public static string Upn => _upn ??= Name(8) ?? string.Empty;

    private static string Read() => Name(3) ?? Environment.UserName;

    /// <summary>GetUserNameEx: 3 = display name, 8 = user principal name. Fails quietly off-domain.</summary>
    private static string? Name(int format)
    {
        try
        {
            var size = 256u;
            var buffer = new StringBuilder((int)size);
            if (GetUserNameEx(format, buffer, ref size) && buffer.Length > 0)
            {
                return buffer.ToString();
            }
        }
        catch (Exception)
        {
            // Not on a domain: nothing.
        }

        return null;
    }

    [DllImport("secur32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetUserNameEx(int nameFormat, StringBuilder userName, ref uint size);
}
