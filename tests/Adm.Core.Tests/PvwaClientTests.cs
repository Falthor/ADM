using System.Net;
using System.Text;
using Adm.Core.Models;
using Adm.Core.Pvwa;

namespace Adm.Core.Tests;

public class PvwaClientTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, string, HttpResponseMessage> _answer;

        public FakeHandler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) => _answer = answer;

        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Calls.Add((request, body));
            return _answer(request, body);
        }
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) };

    [Theory]
    [InlineData("https://pvwa.corp.local", "https://pvwa.corp.local/PasswordVault")]
    [InlineData("https://pvwa.corp.local/PasswordVault/", "https://pvwa.corp.local/PasswordVault")]
    [InlineData("https://pvwa.corp.local/PasswordVault/v10/logon/saml", "https://pvwa.corp.local/PasswordVault")]
    public void Normalize_KeepsTheVaultRoot(string input, string expected)
    {
        Assert.Equal(expected, PvwaClient.Normalize(input));
        Assert.Equal(expected + "/v10/logon/saml", PvwaClient.SamlStartUrl(input));
    }

    [Fact]
    public async Task SamlLogon_PostsTheResponseAndReturnsTheToken()
    {
        var handler = new FakeHandler((_, _) => Ok("\"TOKEN123\""));
        var token = await PvwaClient.LogonWithSamlAsync("https://pvwa.corp.local", "PHNhbWw+", handler);
        Assert.Equal("TOKEN123", token);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("https://pvwa.corp.local/PasswordVault/API/auth/SAML/Logon", call.Request.RequestUri!.ToString());
        Assert.Contains("SAMLResponse=PHNhbWw%2B", call.Body);
        Assert.Contains("apiUse=true", call.Body);
        Assert.False(call.Request.Headers.Contains("Cookie"));
    }

    [Fact]
    public async Task SamlLogon_SendsThePvwaCookiesOfTheBrowser()
    {
        var handler = new FakeHandler((_, _) => Ok("\"T\""));
        await PvwaClient.LogonWithSamlAsync("https://pvwa.corp.local", "X", handler, cookies: "ASP.NET_SessionId=abc; CA11111=def");
        Assert.Equal("ASP.NET_SessionId=abc; CA11111=def", handler.Calls.Single().Request.Headers.GetValues("Cookie").Single());
    }

    [Fact]
    public async Task Search_ReadsAccountsAndSendsTheToken()
    {
        var handler = new FakeHandler((_, _) => Ok("""
            {"value":[{"id":"12_3","name":"Op-srv01","address":"srv01.corp.local","userName":"Administrator","platformId":"WinServerLocal","safeName":"EMERGENCY"}],"count":1}
            """));
        using var client = new PvwaClient("https://pvwa.corp.local/PasswordVault", "TOKEN", handler);
        var accounts = await client.SearchAccountsAsync(" srv01.corp.local ");
        var account = Assert.Single(accounts);
        Assert.Equal(new PvwaAccount("12_3", "Administrator", "srv01.corp.local", "WinServerLocal", "EMERGENCY", "Op-srv01"), account);
        var call = Assert.Single(handler.Calls);
        Assert.Equal("TOKEN", call.Request.Headers.GetValues("Authorization").Single());
        Assert.EndsWith("/API/Accounts?limit=100&search=srv01.corp.local", call.Request.RequestUri!.ToString());
    }

    private const string Rdp = "full address:s:psm.corp.local\r\nusername:s:jdoe\r\nalternate shell:s:psm /u Administrator /a srv01 /c PSM-RDP /t ABC\r\nserver port:i:3390\r\n";

    [Fact]
    public async Task PsmConnect_SendsReasonAndComponent_AndReadsTheRdpFile()
    {
        var handler = new FakeHandler((_, _) => Ok(Rdp));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var settings = (await client.PsmConnectAsync("12_3", "INC0012345", "PSM-RDP")).Rdp!;
        Assert.Equal("psm.corp.local", settings.Server);
        Assert.Equal(3390, settings.Port);
        Assert.Equal("jdoe", settings.UserName);
        Assert.Equal("psm /u Administrator /a srv01 /c PSM-RDP /t ABC", settings.StartProgram);
        Assert.False(settings.UseNla);
        var call = Assert.Single(handler.Calls);
        Assert.EndsWith("/API/Accounts/12_3/PSMConnect", call.Request.RequestUri!.ToString());
        Assert.Contains("\"reason\":\"INC0012345\"", call.Body);
        Assert.Contains("\"ConnectionComponent\":\"PSM-RDP\"", call.Body);
    }

    [Fact]
    public async Task Client_SendsTheBrowserCookies()
    {
        var handler = new FakeHandler((_, _) => Ok("{\"value\":[]}"));
        using var client = new PvwaClient("https://pvwa.corp.local", "", handler, cookies: "CA=1", headers: new Dictionary<string, string> { ["X-CA-Token"] = "abc" });
        Assert.True(await client.IsSignedInAsync());
        await client.SearchAccountsAsync("x");
        var request = handler.Calls.Last().Request;
        Assert.Equal("CA=1", request.Headers.GetValues("Cookie").Single());
        Assert.Equal("abc", request.Headers.GetValues("X-CA-Token").Single());
        Assert.False(request.Headers.Contains("Authorization"));
    }

    [Fact]
    public void RdpText_AcceptsJsonStringAndBase64()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(Rdp);
        Assert.Equal(Rdp, PvwaClient.RdpTextOf(json));
        Assert.Equal(Rdp, PvwaClient.RdpTextOf(Convert.ToBase64String(Encoding.UTF8.GetBytes(Rdp))));
        Assert.Throws<PvwaException>(() => PvwaClient.RdpTextOf("<html>not rdp</html>"));
    }

    [Fact]
    public async Task PsmConnect_AsksAnRdpFile_AndReadsUtf16()
    {
        var bytes = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(Rdp)).ToArray();
        var handler = new FakeHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var settings = (await client.PsmConnectAsync("1", "INC", "PSM-RDP")).Rdp!;
        Assert.Equal("psm.corp.local", settings.Server);
        Assert.Equal("application/octet-stream", handler.Calls.Single().Request.Headers.Accept.Single().MediaType);
    }

    [Fact]
    public void RdpText_InJsonWrapper()
    {
        var wrapped = "{\"Mime\":\"application/x-rdp\",\"Data\":\"" + Convert.ToBase64String(Encoding.UTF8.GetBytes(Rdp)) + "\"}";
        Assert.Equal(Rdp, PvwaClient.RdpTextOf(wrapped));
    }

    [Fact]
    public async Task PsmConnect_GatewayAnswer_IsReturned()
    {
        var handler = new FakeHandler((_, _) => Ok("{\"PSMGWRequest\":\"abc\",\"PSMGWURL\":\"https://gw.corp.local/guac/\"}"));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var result = await client.PsmConnectAsync("1", "INC", "PSM-RDP");
        Assert.Null(result.Rdp);
        Assert.Equal("https://gw.corp.local/guac/", result.Gateway!.Url);
        Assert.Equal("abc", result.Gateway.Request);
    }

    [Fact]
    public async Task PsmConnect_OtherJson_SaysWhatCameBack()
    {
        var handler = new FakeHandler((_, _) => Ok("{\"Other\":1,\"Secret\":\"abc\"}"));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var error = await Assert.ThrowsAsync<PvwaException>(() => client.PsmConnectAsync("1", "INC", "PSM-RDP"));
        Assert.Contains("Secret", error.Message);
        Assert.DoesNotContain("abc", error.Message);
    }

    [Fact]
    public async Task PsmConnect_SendsTheRemoteMachine_AndNoEmptyReason()
    {
        var handler = new FakeHandler((_, _) => Ok(Rdp));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        await client.PsmConnectAsync("7_1", string.Empty, "PSM-RDP", remoteMachine: "srv01.dom3.corp");
        var body = handler.Calls.Single().Body;
        Assert.Contains("\"PSMRemoteMachine\":{\"value\":\"srv01.dom3.corp\"}", body);
        Assert.DoesNotContain("reason", body);
    }

    [Fact]
    public async Task SupportAccounts_StartWithTheName_InTheDomain()
    {
        const string list = "{\"value\":["
            + "{\"id\":\"1\",\"userName\":\"ZZAGOP001\",\"address\":\"dom3.corp\",\"safeName\":\"S\"},"
            + "{\"id\":\"2\",\"userName\":\"ZZAGOP002\",\"address\":\"dom4.corp\",\"safeName\":\"S\"},"
            + "{\"id\":\"3\",\"userName\":\"XZZAGOP003\",\"address\":\"dom3.corp\",\"safeName\":\"S\"},"
            + "{\"id\":\"4\",\"userName\":\"zzagop004\",\"address\":\"DOM3\",\"safeName\":\"S\",\"LockedBy\":\"jdupont\"}]}";
        var handler = new FakeHandler((request, _) => request.RequestUri!.AbsolutePath.Contains("ExtendedAccounts") ? new HttpResponseMessage(HttpStatusCode.NotFound) : Ok(list));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var found = await client.SearchSupportAccountsAsync("zzagop0", "dom3.corp", Array.Empty<string>());
        Assert.Equal(new[] { "1", "4" }, found.Select(f => f.Account.Id));
        Assert.Equal("jdupont", found[1].Lock.LockedBy);
        Assert.False(found[0].Lock.Known);
    }

    [Fact]
    public void Gateway_NeedsHttpsUrl()
    {
        Assert.Null(PvwaClient.GatewayOf("{\"PSMGWRequest\":\"abc\",\"PSMGWURL\":\"http://gw\"}"));
        Assert.Null(PvwaClient.GatewayOf("full address:s:x"));
    }

    [Fact]
    public void ParseRdp_PortInAddress()
    {
        var settings = PvwaClient.ParseRdpFile("full address:s:psm.corp.local:3391\nusername:s:x");
        Assert.Equal("psm.corp.local", settings.Server);
        Assert.Equal(3391, settings.Port);
    }

    [Fact]
    public async Task Retrieve_ReturnsThePassword()
    {
        var handler = new FakeHandler((_, _) => Ok("\"S3cr\\\"et\""));
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        Assert.Equal("S3cr\"et", await client.RetrievePasswordAsync("12_3", "INC1"));
        Assert.Contains("\"ActionType\":\"show\"", handler.Calls.Single().Body);
    }

    [Fact]
    public async Task Unauthorized_IsReportedAsExpiredSession()
    {
        var handler = new FakeHandler((_, _) => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("{\"ErrorCode\":\"PASWS013E\",\"ErrorMessage\":\"Session expired\"}") });
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var error = await Assert.ThrowsAsync<PvwaException>(() => client.SearchAccountsAsync("srv01"));
        Assert.True(error.IsUnauthorized);
    }

    [Fact]
    public async Task OtherErrors_ShowTheServerMessage()
    {
        var handler = new FakeHandler((_, _) => new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{\"ErrorCode\":\"ITATS\",\"ErrorMessage\":\"No permission\"}") });
        using var client = new PvwaClient("https://pvwa.corp.local", "TOKEN", handler);
        var error = await Assert.ThrowsAsync<PvwaException>(() => client.RetrievePasswordAsync("1", "r"));
        Assert.False(error.IsUnauthorized);
        Assert.Contains("No permission", error.Message);
        Assert.Contains("403", error.Message);
    }

    [Theory]
    [InlineData("frclw01a008013.ppprivmgmt.intraxa", "frclw01a008013", true)]
    [InlineData("frclw01a008013.ppprivmgmt.intraxa", "FRCLW01A008013.ppprivmgmt.intraxa", true)]
    [InlineData("frclw01a008013", "frclw01a008013.ppprivmgmt.intraxa", true)]
    [InlineData("frclw01a008013.ppprivmgmt.intraxa", "frclw01a00801", false)]
    [InlineData("frclw01a008013.a.intraxa", "frclw01a008013.b.intraxa", false)]
    [InlineData("frclw01a008013.ppprivmgmt.intraxa", "localadm", false)]
    public void SameComputer(string address, string typed, bool expected) => Assert.Equal(expected, PvwaClient.IsSameComputer(address, typed));

    [Fact]
    public async Task EmergencySearch_OnlyEmergencySafes_OnlyTheComputer()
    {
        var handler = new FakeHandler((request, _) =>
        {
            var url = Uri.UnescapeDataString(request.RequestUri!.ToString());
            if (url.Contains("/API/Safes"))
            {
                return Ok("""{"value":[{"safeName":"ZZ_AGO_D_WIN_SRVADM_EMG"},{"safeName":"WIN_SRVADM_EMG_OLD"}],"count":2}""");
            }

            Assert.Contains("filter=safeName eq ZZ_AGO_D_WIN_SRVADM_EMG", url);
            return Ok("""
                {"value":[
                  {"id":"1","userName":"localadm","address":"srv01.corp.intraxa","platformId":"P","safeName":"ZZ_AGO_D_WIN_SRVADM_EMG"},
                  {"id":"2","userName":"localadm","address":"srv011.corp.intraxa","platformId":"P","safeName":"ZZ_AGO_D_WIN_SRVADM_EMG"},
                  {"id":"3","userName":"sup_x","address":"srv01.corp.intraxa","platformId":"P","safeName":"SUPPORT"}]}
                """);
        });
        using var client = new PvwaClient("https://pvwa", "T", handler);
        var result = await client.SearchEmergencyAsync("srv01", new[] { "WIN_SRVADM_EMG" });
        Assert.Equal(new[] { "ZZ_AGO_D_WIN_SRVADM_EMG" }, result.Safes);
        Assert.Equal("1", Assert.Single(result.Accounts).Id);
    }

    [Fact]
    public async Task EmergencySearch_NoSafe_SearchesNothing()
    {
        var handler = new FakeHandler((_, _) => Ok("""{"value":[],"count":0}"""));
        using var client = new PvwaClient("https://pvwa", "T", handler);
        var result = await client.SearchEmergencyAsync("srv01", new[] { "WIN_SRVADM_EMG" });
        Assert.Empty(result.Safes);
        Assert.Empty(result.Accounts);
        Assert.Single(handler.Calls);
    }

    [Fact]
    public void SafeSuffixes_DefaultAndList()
    {
        Assert.Equal(new[] { "WIN_SRVADM_EMG" }, new ItConfig().EmergencySafeSuffixes());
        Assert.Equal(new[] { "A_EMG", "B_EMG" }, new ItConfig { EmergencySafeSuffix = "A_EMG; B_EMG" }.EmergencySafeSuffixes());
    }

    [Fact]
    public void EmergencyUrl_FallsBackToFirstPlatform()
    {
        var config = new ItConfig { Platforms = { new Platform { Id = "a" }, new Platform { Id = "b", PvwaUrl = "https://b/PasswordVault" } } };
        Assert.Equal("https://b/PasswordVault", config.ResolveEmergencyPvwaUrl());
        config.EmergencyPvwaUrl = " https://e/PasswordVault ";
        Assert.Equal("https://e/PasswordVault", config.ResolveEmergencyPvwaUrl());
    }
}
