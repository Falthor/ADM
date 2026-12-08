using Adm.Core.KeePass;
using Adm.Core.Models;

namespace Adm.Core.Tests;

public class SessionPasswordCacheTests
{
    private static SessionPasswordCache NewCache() => new(p => "enc:" + new string(p.Reverse().ToArray()), s => new string(s["enc:".Length..].Reverse().ToArray()));

    [Fact]
    public void Keep_ThenGet_ReturnsPassword_OnlyForSameLogin()
    {
        var cache = NewCache();
        cache.Keep("rec", "PSM Recette", new PsmCredential("agoreau", "s3cret"));

        Assert.Equal("s3cret", cache.Get("rec", "AGOREAU")!.Password);
        Assert.Null(cache.Get("rec", "other"));
        Assert.Null(cache.Get("prod", "agoreau"));
        Assert.Equal(new[] { "PSM Recette (agoreau)" }, cache.Labels);
    }

    [Fact]
    public void ForgetAndClear_RemoveAndNotify()
    {
        var cache = NewCache();
        var changes = 0;
        cache.Changed += (_, _) => changes++;
        cache.Keep("a", "A", new PsmCredential("u", "p"));
        cache.Keep("b", "B", new PsmCredential("u", "p"));
        cache.Forget("a");
        Assert.Equal(1, cache.Count);
        cache.Clear();
        Assert.Equal(0, cache.Count);
        Assert.Equal(4, changes);
    }

    [Fact]
    public void LoginMode_ManualWinsOverKeePass()
    {
        var settings = new UserSettings();
        Assert.Equal(PsmLoginMode.None, settings.LoginModeOf("p"));
        settings.PlatformCredentials["p"] = new KeePassEntryRef("ab", "PSM\\x");
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("p"));
        settings.PlatformManualLogins["P"] = "agoreau";
        Assert.Equal(PsmLoginMode.Manual, settings.LoginModeOf("p"));
        Assert.Equal("agoreau", settings.Clone().PlatformManualLogins["p"]);
    }
}

public class KeePassListTests
{
    [Fact]
    public void ListResponse_RoundTripsTree_WithoutPasswords()
    {
        var line = BridgeProtocol.ListResponse(new[]
        {
            new[] { BridgeProtocol.GroupRecord, "R", "", "Pass_BDD2" },
            new[] { BridgeProtocol.GroupRecord, "G1", "R", "Général" },
            new[] { BridgeProtocol.EntryRecord, "AB12", "G1", "Login GAD", "CORP\\agoreau" },
            new[] { BridgeProtocol.EntryRecord, "CD34", "R", "Sans nom", "" },
        });

        var tree = KeePassBridgeClient.ParseListResponse(line);
        Assert.Equal(new[] { "Pass_BDD2" }, tree.Databases.Select(d => d.Name));
        Assert.Equal("Général", tree.ChildGroups("R").Single().Name);
        var entry = tree.EntriesOf("G1").Single();
        Assert.Equal("CORP\\agoreau", entry.UserName);
        Assert.Equal("Général\\Login GAD", tree.PathOf(entry));
        Assert.Equal("Sans nom", tree.PathOf(tree.EntriesOf("R").Single()));
    }

    [Fact]
    public void SetLoginMode_RemovesOtherMethods()
    {
        var settings = new UserSettings();
        settings.SetLoginMode("p", PsmLoginMode.Manual, manualLogin: "agoreau");
        settings.SetLoginMode("p", PsmLoginMode.KeePassList);
        Assert.Equal(PsmLoginMode.KeePassList, settings.LoginModeOf("p"));
        Assert.Empty(settings.PlatformManualLogins);
        settings.SetLoginMode("P", PsmLoginMode.KeePass, new KeePassEntryRef("AB", "x"));
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("p"));
        Assert.Empty(settings.PlatformKeePassPrompt);
        settings.SetLoginMode("p", PsmLoginMode.None);
        Assert.Equal(PsmLoginMode.None, settings.LoginModeOf("p"));
    }
}
