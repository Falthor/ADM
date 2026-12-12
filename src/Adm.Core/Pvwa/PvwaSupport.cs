using System.Text.Json;

namespace Adm.Core.Pvwa;

/// <summary>Lock of an account (exclusive use), as far as the PVWA tells it.</summary>
public sealed record PvwaLock(bool Known, string LockedBy, DateTimeOffset? Since)
{
    public static PvwaLock Unknown { get; } = new(false, string.Empty, null);

    public static PvwaLock Free { get; } = new(true, string.Empty, null);

    public bool IsLocked => LockedBy.Length > 0;
}

/// <summary>A support account found for "compte + machine", with its lock.</summary>
public sealed record PvwaSupportAccount(PvwaAccount Account, PvwaLock Lock);

/// <summary>
/// Text typed in the support account search: first word = start of the account name, other words =
/// parts the address must contain ("ZZAGOP0 pp").
/// </summary>
public sealed record PvwaAccountQuery(string Name, IReadOnlyList<string> AddressWords)
{
    public bool Matches(PvwaAccount account) =>
        account.UserName.StartsWith(Name, StringComparison.OrdinalIgnoreCase)
        && AddressWords.All(w => account.Address.Contains(w, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Helpers of the "PVWA (SSO)" PSM method: domain of a machine and lock fields.</summary>
public static class PvwaSupport
{
    /// <summary>Domain of a FQDN ("srv01.dom3.corp" → "dom3.corp"); empty for a short name or an IP address.</summary>
    public static string DomainOf(string fqdn)
    {
        var host = (fqdn ?? string.Empty).Trim().TrimEnd('.');
        if (System.Net.IPAddress.TryParse(host, out _))
        {
            return string.Empty;
        }

        var dot = host.IndexOf('.');
        return dot > 0 && dot < host.Length - 1 ? host[(dot + 1)..] : string.Empty;
    }

    /// <summary>Splits the search text: first word = account name start, then address parts.</summary>
    public static PvwaAccountQuery ParseQuery(string text)
    {
        var words = (text ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new PvwaAccountQuery(words.Length > 0 ? words[0] : string.Empty, words.Skip(1).ToList());
    }

    /// <summary>Address cut around the first address word found: (before, match, after) for highlighting.</summary>
    public static (string Before, string Match, string After) Highlight(string address, IReadOnlyList<string> words)
    {
        foreach (var word in words)
        {
            var at = address.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (at >= 0)
            {
                return (address[..at], address.Substring(at, word.Length), address[(at + word.Length)..]);
            }
        }

        return (address, string.Empty, string.Empty);
    }

    /// <summary>Key under which an entry remembers its PVWA account: the search it answers ("name|domain").</summary>
    public static string RememberKey(string name, string domain) => $"{name.Trim()}|{domain.Trim()}".ToLowerInvariant();

    /// <summary>"ZZAGOP003@corp.example" → ("ZZAGOP003", "corp.example"); no '@' → (text, "").</summary>
    public static (string Name, string Domain) SplitAccount(string account)
    {
        var text = (account ?? string.Empty).Trim();
        var at = text.LastIndexOf('@');
        return at > 0 && at < text.Length - 1 ? (text[..at].Trim(), text[(at + 1)..].Trim()) : (text, string.Empty);
    }

    /// <summary>
    /// Value written in the "Support account" field for a chosen account: "name@$DOMAIN_NAME$" when
    /// asked and the account belongs to the domain of the folder above (it then follows the folder),
    /// else "name@address".
    /// </summary>
    public static string FillValue(PvwaAccount account, string folderDomain, bool useVariable) =>
        useVariable && CanUseDomainVariable(account, folderDomain)
            ? $"{account.UserName}@$DOMAIN_NAME$"
            : account.Address.Length > 0 ? $"{account.UserName}@{account.Address}" : account.UserName;

    /// <summary>The account's address is exactly the domain of the folder above.</summary>
    public static bool CanUseDomainVariable(PvwaAccount account, string folderDomain) =>
        folderDomain.Trim().Length > 0 && string.Equals(account.Address.Trim().TrimEnd('.'), folderDomain.Trim().TrimEnd('.'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Order of the search list: free accounts, then not yet known, then locked (own lock first); by name then address.</summary>
    public static IReadOnlyList<PvwaSupportAccount> Ordered(IEnumerable<PvwaSupportAccount> accounts, string currentUser) =>
        accounts
            .OrderBy(a => !a.Lock.Known ? 1 : !a.Lock.IsLocked ? 0 : string.Equals(a.Lock.LockedBy, currentUser, StringComparison.OrdinalIgnoreCase) ? 2 : 3)
            .ThenBy(a => a.Account.UserName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.Account.Address, StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>
    /// True when the account belongs to the domain: its address is the domain (FQDN or NetBIOS
    /// short name), or a machine of that domain.
    /// </summary>
    public static bool IsInDomain(string address, string domain)
    {
        var a = (address ?? string.Empty).Trim().TrimEnd('.');
        var d = (domain ?? string.Empty).Trim().TrimEnd('.');
        if (a.Length == 0 || d.Length == 0)
        {
            return false;
        }

        if (string.Equals(a, d, StringComparison.OrdinalIgnoreCase) || a.EndsWith("." + d, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // NetBIOS name of the domain ("DOM3") against its DNS name ("dom3.corp.intraxa").
        return !a.Contains('.') && string.Equals(a, d.Split('.')[0], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads a lock from a PVWA JSON object (account or account details): any property named like
    /// "lockedBy"/"LockedByUser" (also inside nested objects), and a date "locked...Date/Time/On".
    /// Unknown when the object says nothing about locks.
    /// </summary>
    public static PvwaLock LockOf(JsonElement element)
    {
        string? by = null;
        DateTimeOffset? since = null;
        var sawLockField = false;
        Walk(element, 0);
        return by is { Length: > 0 } ? new PvwaLock(true, by, since) : sawLockField ? PvwaLock.Free : PvwaLock.Unknown;

        void Walk(JsonElement e, int depth)
        {
            if (depth > 4)
            {
                return;
            }

            if (e.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in e.EnumerateArray())
                {
                    Walk(item, depth + 1);
                }

                return;
            }

            if (e.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var p in e.EnumerateObject())
            {
                var name = p.Name.ToLowerInvariant();
                if (name.StartsWith("lockedby", StringComparison.Ordinal) || name is "lockowner" or "lockedbyuser")
                {
                    sawLockField = true;
                    var value = p.Value.ValueKind switch
                    {
                        JsonValueKind.String => p.Value.GetString(),
                        JsonValueKind.Object => FirstString(p.Value, "userName", "username", "name"),
                        _ => null,
                    };
                    if (value is { Length: > 0 } && by is null)
                    {
                        by = value.Trim();
                    }
                }
                else if (name is "locked" or "islocked")
                {
                    sawLockField = true;
                }
                else if (name.StartsWith("locked", StringComparison.Ordinal) && (name.EndsWith("date", StringComparison.Ordinal)
                    || name.EndsWith("time", StringComparison.Ordinal) || name.EndsWith("on", StringComparison.Ordinal)))
                {
                    since ??= DateOf(p.Value);
                }
                else if (p.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    Walk(p.Value, depth + 1);
                }
            }
        }
    }

    private static string? FirstString(JsonElement e, params string[] names)
    {
        foreach (var p in e.EnumerateObject())
        {
            if (names.Any(n => string.Equals(n, p.Name, StringComparison.OrdinalIgnoreCase)) && p.Value.ValueKind == JsonValueKind.String)
            {
                return p.Value.GetString();
            }
        }

        return null;
    }

    private static DateTimeOffset? DateOf(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var seconds) && seconds > 0)
        {
            // The PVWA gives Unix times in seconds (sometimes milliseconds).
            return seconds > 100_000_000_000 ? DateTimeOffset.FromUnixTimeMilliseconds(seconds) : DateTimeOffset.FromUnixTimeSeconds(seconds);
        }

        return value.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var date)
            ? date
            : null;
    }
}
