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
