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
