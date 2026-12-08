using System.Globalization;
using System.Text.RegularExpressions;
using Adm.Core.Localization;

namespace Adm.Core.Tests;

public class LocalizationTests
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");

    [Fact]
    public void EveryKeyIsTranslated_WithTheSamePlaceholders()
    {
        var keys = Loc.Keys();
        Assert.True(keys.Count > 200);
        foreach (var key in keys)
        {
            var fr = Loc.Exact(key, French);
            var en = Loc.Exact(key, English);
            Assert.False(string.IsNullOrWhiteSpace(en), $"Missing English text for {key}");
            Assert.Equal(Placeholders(fr!), Placeholders(en!));
        }
    }

    [Fact]
    public void EveryKeyUsedInTheSourcesExists()
    {
        var keys = Loc.Keys().ToHashSet();
        var root = FindRepoRoot();
        var used = new List<(string File, string Key)>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".cs") || f.EndsWith(".xaml")) && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith("TExtension.cs")))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{l:T (\w+)\}|Loc\.[TF]\(""(\w+)""|""(\w+)"" : ""(\w+)""\)"))
            {
                foreach (var g in m.Groups.Cast<Group>().Skip(1).Where(g => g.Success))
                {
                    used.Add((Path.GetFileName(file), g.Value));
                }
            }
        }

        Assert.True(used.Count > 200);
        Assert.Empty(used.Where(u => !keys.Contains(u.Key)).Select(u => $"{u.File}: {u.Key}"));
    }

    [Fact]
    public void Language_UserChoiceThenItThenWindows()
    {
        Assert.Equal("en", Loc.Resolve("en", "fr", French).Name);
        Assert.Equal("fr", Loc.Resolve("", "fr", English).Name);
        Assert.Equal("fr", Loc.Resolve("", "", CultureInfo.GetCultureInfo("fr-CA")).Name);
        Assert.Equal("en", Loc.Resolve(null, null, CultureInfo.GetCultureInfo("de-DE")).Name);
    }

    [Fact]
    public void English_IsServedWhenChosen()
    {
        var previous = Loc.Culture;
        try
        {
            Loc.Culture = English;
            Assert.Equal("Cancel", Loc.T("Annuler"));
            Assert.Equal("Delete \"X\"?", Loc.F("Main_DeleteEntry", "X"));
            Loc.Culture = French;
            Assert.Equal("Annuler", Loc.T("Annuler"));
        }
        finally
        {
            Loc.Culture = previous;
        }
    }

    private static List<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Distinct().OrderBy(v => v).ToList();

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "Adm.Core")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
