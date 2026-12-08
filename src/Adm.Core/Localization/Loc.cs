using System.Globalization;
using System.Resources;

namespace Adm.Core.Localization;

/// <summary>
/// Interface texts in French (Strings.resx, neutral language) and English (Strings.en.resx).
/// The language is chosen once at start-up; changing it applies at the next start.
/// </summary>
public static class Loc
{
    public const string Automatic = "";
    public const string French = "fr";
    public const string English = "en";

    private static readonly ResourceManager Resources = new("Adm.Core.Localization.Strings", typeof(Loc).Assembly);

    public static CultureInfo Culture { get; set; } = CultureInfo.GetCultureInfo(French);

    /// <summary>Text for <paramref name="key"/>; "[key]" if missing, so a gap shows instead of crashing.</summary>
    public static string T(string key) => Resources.GetString(key, Culture) ?? $"[{key}]";

    /// <summary>Formatted text: <paramref name="key"/> holds {0}, {1}… placeholders.</summary>
    public static string F(string key, params object?[] args) => string.Format(Culture, T(key), args);

    /// <summary>
    /// Language to use: the user's choice, else the IT default, else Windows' language
    /// (French for any French culture, English otherwise).
    /// </summary>
    public static CultureInfo Resolve(string? userChoice, string? itDefault, CultureInfo windows)
    {
        foreach (var choice in new[] { userChoice, itDefault })
        {
            if (choice is French or English)
            {
                return CultureInfo.GetCultureInfo(choice);
            }
        }

        return CultureInfo.GetCultureInfo(windows.TwoLetterISOLanguageName == French ? French : English);
    }

    /// <summary>Every key of the neutral (French) table, for checks.</summary>
    public static IReadOnlyList<string> Keys() =>
        Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true)!
            .Cast<System.Collections.DictionaryEntry>()
            .Select(e => (string)e.Key)
            .ToList();

    /// <summary>The value of <paramref name="key"/> in exactly <paramref name="culture"/>, without falling back.</summary>
    public static string? Exact(string key, CultureInfo culture) =>
        Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(key);
}
