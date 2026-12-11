using System.Globalization;
using System.Reflection;

namespace Adm.App.Infrastructure;

/// <summary>Version, channel, commit and build date of ADM.exe (Paramètres › À propos, journal).</summary>
public static class AppInfo
{
    private static readonly Assembly Assembly = typeof(AppInfo).Assembly;

    /// <summary>"0.1.0".</summary>
    public static string Version => Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";

    /// <summary>First 7 characters of the commit the build comes from, or empty.</summary>
    public static string Commit
    {
        get
        {
            var informational = Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
            var plus = informational.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? string.Empty : informational[(plus + 1)..] is { Length: >= 7 } sha ? sha[..7] : informational[(plus + 1)..];
        }
    }

    /// <summary>"dev · abc1234" or "local".</summary>
    public static string Channel
    {
        get
        {
            var channel = Metadata("AdmChannel") ?? "local";
            return Commit.Length > 0 ? $"{channel} · {Commit}" : channel;
        }
    }

    /// <summary>Build date (local time), or null when unknown.</summary>
    public static DateTime? BuildDate =>
        DateTime.TryParse(Metadata("AdmBuildDate"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var date)
            ? date.ToLocalTime()
            : null;

    private static string? Metadata(string key) =>
        Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == key)?.Value;
}
