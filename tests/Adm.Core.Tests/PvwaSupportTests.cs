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
}
