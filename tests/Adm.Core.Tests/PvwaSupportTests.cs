using System.Text.Json;
using Adm.Core.Models;
using Adm.Core.Pvwa;
using Xunit;

namespace Adm.Core.Tests;

public class PvwaSupportTests
{
    [Theory]
    [InlineData("srvapp01.dom3.corp.intraxa", "dom3.corp.intraxa")]
    [InlineData("SRVAPP01", "")]
    [InlineData("10.0.0.1", "")]
    public void DomainOf_TakesTheEndOfTheFqdn(string fqdn, string domain) => Assert.Equal(domain, PvwaSupport.DomainOf(fqdn));

    [Theory]
    [InlineData("dom3.corp.intraxa", true)]
    [InlineData("DOM3", true)]
    [InlineData("srv9.dom3.corp.intraxa", true)]
    [InlineData("dom4.corp.intraxa", false)]
    [InlineData("", false)]
    public void IsInDomain(string address, bool expected) => Assert.Equal(expected, PvwaSupport.IsInDomain(address, "dom3.corp.intraxa"));

    [Fact]
    public void LockOf_ReadsLockedByAndDate()
    {
        using var json = JsonDocument.Parse("{\"id\":\"1\",\"Details\":{\"LockedBy\":\"jdupont\",\"LockedDate\":1765270920}}");
        var lockInfo = PvwaSupport.LockOf(json.RootElement);
        Assert.True(lockInfo.IsLocked);
        Assert.Equal("jdupont", lockInfo.LockedBy);
        Assert.NotNull(lockInfo.Since);
    }

    [Fact]
    public void LockOf_FreeOrUnknown()
    {
        using var free = JsonDocument.Parse("{\"LockedBy\":\"\"}");
        Assert.Equal(PvwaLock.Free, PvwaSupport.LockOf(free.RootElement));
        using var none = JsonDocument.Parse("{\"id\":\"1\",\"userName\":\"x\"}");
        Assert.False(PvwaSupport.LockOf(none.RootElement).Known);
    }

    [Fact]
    public void DefaultMethod_AppliesOnlyToUnconfiguredPlatforms()
    {
        var settings = new UserSettings();
        var platforms = new[] { new Platform { Id = "pvwa-sso", DefaultMethod = "pvwa" }, new Platform { Id = "psm" } };
        Assert.True(settings.ApplyDefaultMethods(platforms));
        Assert.Equal(PsmLoginMode.Pvwa, settings.LoginModeOf("pvwa-sso"));
        Assert.Equal(PsmLoginMode.None, settings.LoginModeOf("psm"));

        settings.SetLoginMode("pvwa-sso", PsmLoginMode.Manual, manualLogin: "me");
        Assert.False(settings.ApplyDefaultMethods(platforms));
        Assert.Equal(PsmLoginMode.Manual, settings.LoginModeOf("pvwa-sso"));
    }

    private static PvwaSupportAccount Acc(string name, string address, PvwaLock lockInfo) =>
        new(new PvwaAccount(name + address, name, address, "P", "S", name), lockInfo);

    [Theory]
    [InlineData("ZZAGOP003@corp.example", "ZZAGOP003", "corp.example")]
    [InlineData(" ZZAGOP003 ", "ZZAGOP003", "")]
    [InlineData("ZZAGOP003@", "ZZAGOP003@", "")]
    [InlineData("$SUPPORT$", "$SUPPORT$", "")]
    public void SplitAccount_SeparatesNameAndDomain(string text, string name, string domain) =>
        Assert.Equal((name, domain), PvwaSupport.SplitAccount(text));

    [Fact]
    public void FillValue_UsesVariableOnlyForTheFolderDomain()
    {
        var account = new PvwaAccount("1", "ZZAGOP003", "corp.example", "P", "S", "n");
        Assert.Equal("ZZAGOP003@$DOMAIN_NAME$", PvwaSupport.FillValue(account, "CORP.example", true));
        Assert.Equal("ZZAGOP003@corp.example", PvwaSupport.FillValue(account, "corp.example", false));
        Assert.Equal("ZZAGOP003@corp.example", PvwaSupport.FillValue(account, "other.example", true));
        Assert.Equal("ZZAGOP003@corp.example", PvwaSupport.FillValue(account, string.Empty, true));
        Assert.Equal("ZZAGOP003", PvwaSupport.FillValue(account with { Address = string.Empty }, string.Empty, true));
    }

    [Fact]
    public void RememberKey_MatchesTheConnectionSearch() =>
        Assert.Equal(PvwaSupport.RememberKey("ZZAGOP003", "corp.example"), PvwaSupport.RememberKey(" zzagop003", "CORP.EXAMPLE "));

    [Fact]
    public void Ordered_FreeFirstThenUnknownThenOwnLockThenOthers()
    {
        var list = new[]
        {
            Acc("ZZAGOP004", "d", new PvwaLock(true, "U99999", null)),
            Acc("ZZAGOP003", "d", PvwaLock.Unknown),
            Acc("ZZAGOP002", "d", new PvwaLock(true, "me", null)),
            Acc("ZZAGOP005", "d", PvwaLock.Free),
            Acc("ZZAGOP001", "d", PvwaLock.Free),
        };
        var names = PvwaSupport.Ordered(list, "ME").Select(a => a.Account.UserName).ToArray();
        Assert.Equal(new[] { "ZZAGOP001", "ZZAGOP005", "ZZAGOP003", "ZZAGOP002", "ZZAGOP004" }, names);
    }

    [Fact]
    public void ParseQuery_FirstWordIsAccountOthersAreAddressParts()
    {
        var query = PvwaSupport.ParseQuery("  ZZAGOP0   pp fr ");
        Assert.Equal("ZZAGOP0", query.Name);
        Assert.Equal(new[] { "pp", "fr" }, query.AddressWords);
        Assert.True(query.Matches(new PvwaAccount("1", "zzagop012", "APP.corp.fr", "P", "S", "n")));
        Assert.False(query.Matches(new PvwaAccount("2", "ZZAGOP012", "app.corp.example", "P", "S", "n")));
        Assert.False(query.Matches(new PvwaAccount("3", "XZAGOP012", "app.corp.fr", "P", "S", "n")));
        Assert.Empty(PvwaSupport.ParseQuery("ZZAGOP0").AddressWords);
    }

    [Fact]
    public void Highlight_CutsAroundTheFirstWordFound() =>
        Assert.Equal(("a", "PP", ".corp.example"), PvwaSupport.Highlight("aPP.corp.example", new[] { "zz", "pp" }));
}
