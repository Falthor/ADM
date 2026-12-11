using Adm.Core.Models;
using Adm.Core.Pvwa;
using Adm.Core.Transfer;

namespace Adm.Core.Tests;

/// <summary>Fixes of the security audit of 2026-12-11 (lot 1).</summary>
public class AuditFixesTests
{
    [Theory]
    [InlineData("http://pvwa.corp.example/PasswordVault")]
    [InlineData("pvwa.corp.example")]
    [InlineData("ftp://pvwa.corp.example")]
    [InlineData("")]
    [InlineData("https://")]
    public void Pvwa_RefusesAnythingButHttps(string url)
    {
        Assert.False(PvwaClient.IsHttps(url));
        Assert.Throws<PvwaException>(() => new PvwaClient(url, "T"));
        Assert.ThrowsAsync<PvwaException>(() => PvwaClient.LogonWithSamlAsync(url, "x"));
    }

    [Fact]
    public void Pvwa_AcceptsHttps()
    {
        Assert.True(PvwaClient.IsHttps(" https://pvwa.corp.example/PasswordVault/ "));
        using var client = new PvwaClient("https://pvwa.corp.example", "T");
    }

    [Theory]
    [InlineData("https://gw.corp.example/guac/#/client", true)]
    [InlineData("https://GW.corp.example/other", true)]
    [InlineData("http://gw.corp.example/guac", false)]
    [InlineData("https://gw.corp.example:8443/guac", false)]
    [InlineData("https://evil.example/", false)]
    [InlineData("https://gw.corp.example.evil.example/", false)]
    [InlineData(null, false)]
    public void Gateway_OnlyItsOwnHttpsOrigin(string? candidate, bool expected)
    {
        Assert.Equal(expected, PvwaClient.IsSameHttpsOrigin("https://gw.corp.example/guac/", candidate));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(200_000, true)]
    [InlineData(1_000_000, true)]
    [InlineData(1_000_001, false)]
    [InlineData(int.MaxValue, false)]
    [InlineData(1_000, false)]
    [InlineData(-5, false)]
    public void ExportProtection_BoundsIterations(int iterations, bool wellFormed)
    {
        var (protection, _) = ExportProtection.Create("secret");
        protection.Iterations = iterations;
        Assert.Equal(wellFormed, protection.IsWellFormed());
        if (!wellFormed)
        {
            Assert.Null(protection.Open("secret"));
        }
    }

    [Fact]
    public void ExportProtection_RefusesOddSaltOrCheck()
    {
        var (protection, _) = ExportProtection.Create("secret");
        Assert.NotNull(protection.Open("secret"));
        protection.Salt = Convert.ToBase64String(new byte[64]);
        Assert.False(protection.IsWellFormed());

        (protection, _) = ExportProtection.Create("secret");
        protection.Check = ExportProtection.Prefix + new string('A', 5000);
        Assert.False(protection.IsWellFormed());
    }

    [Fact]
    public void Json_ImportWithForgedIterations_IsRefused()
    {
        var (workspace, _, _, _) = Sample.Build();
        var json = AdmJsonFormat.Write(ExportSet.Collect(workspace, ExportScope.All, null, true), workspace.Data.Variables, withVariableValues: false, exportPassword: "secret", s => s);
        var forged = System.Text.RegularExpressions.Regex.Replace(json, "\"iterations\":\\s*\\d+", "\"iterations\": 2000000000");
        Assert.NotEqual(json, forged);
        Assert.Throws<TransferException>(() => AdmJsonFormat.Read(forged, "forged.json"));
        Assert.NotNull(AdmJsonFormat.Read(json, "ok.json"));
    }

    [Theory]
    [InlineData("=cmd|' /C calc'!A0", "'=cmd|' /C calc'!A0")]
    [InlineData("+33 1", "'+33 1")]
    [InlineData("-x", "'-x")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    [InlineData("$SUPPORT$", "$SUPPORT$")]
    [InlineData("srv-01", "srv-01")]
    [InlineData("", "")]
    public void Csv_NeutralizesFormulas_AndReadsThemBack(string value, string written)
    {
        Assert.Equal(written, CsvFormat.Neutralize(value));
        Assert.Equal(value, CsvFormat.Unneutralize(CsvFormat.Neutralize(value)));
    }

    [Fact]
    public void Csv_RoundTrip_KeepsAFormulaLikeDescription()
    {
        var (workspace, _, _, server) = Sample.Build();
        server.Description = "=HYPERLINK(\"http://x\")";
        var csv = CsvFormat.Write(ExportSet.Collect(workspace, ExportScope.All, null, true), workspace);
        Assert.Contains("'=HYPERLINK", csv);
        Assert.DoesNotContain(";=HYPERLINK", csv);
        var back = CsvFormat.Read(csv, "x.csv").Items.Select(i => i.Entry).OfType<ConnectionEntry>().Single(e => e.Name == server.Name);
        Assert.Equal(server.Description, back.Description);
    }
}
