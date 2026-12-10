using Adm.Core.Models;
using Adm.Core.Transfer;
using Xunit;

namespace Adm.Core.Tests;

public class RdmKeePassImportTests
{
    private const string Xml = """
        <?xml version="1.0" encoding="utf-8"?>
        <ArrayOfConnection>
          <Connection><ConnectionType>Group</ConnectionType><Group>_Credentials Keepass</Group><Name>_Credentials Keepass</Name></Connection>
          <Connection><ConnectionType>Group</ConnectionType><Group>Serveurs</Group><Name>Serveurs</Name></Connection>
          <Connection>
            <ConnectionType>Credential</ConnectionType><Group>_Credentials Keepass</Group><ID>c-admin</ID><Name>AD – admin</Name>
            <Credentials><CredentialType>KeePass</CredentialType><KeepassDatabase>\\partage.corp.example\equipe\ad.kdbx</KeepassDatabase>
              <KeepassName>Domaines\AD – admin</KeepassName><KeepassUuid>0123456789abcdef0123456789abcdef</KeepassUuid></Credentials>
          </Connection>
          <Connection>
            <ConnectionType>Credential</ConnectionType><Group>_Credentials Keepass</Group><ID>c-nps</ID><Name>NPS – local</Name>
            <Credentials><CredentialType>KeePass</CredentialType><KeepassDatabase>D:\KeePass\nps.kdbx</KeepassDatabase><KeepassName>NPS\local</KeepassName></Credentials>
          </Connection>
          <Connection>
            <ConnectionType>RDPConfigured</ConnectionType><Group>Serveurs</Group><Name>SRV-AD07</Name><Url>psm01.corp.example</Url>
            <RDP><AlternateShell>psm /u SUPADM001 /a srv-ad07.corp.example /c PSM-RDP</AlternateShell></RDP>
            <CredentialConnectionID>c-admin</CredentialConnectionID>
          </Connection>
          <Connection>
            <ConnectionType>RDPConfigured</ConnectionType><Group>Serveurs</Group><Name>SRV-NPS01</Name><Url>10.0.0.34</Url>
            <CredentialConnectionSavedPath>_Credentials Keepass\NPS – local</CredentialConnectionSavedPath>
          </Connection>
        </ArrayOfConnection>
        """;

    [Fact]
    public void Read_SortsKindsAndLinksCredentials()
    {
        var package = RdmFormat.Read(Xml, "x.rdm");

        Assert.DoesNotContain(package.Items, i => i.IsFolder && i.Entry.Name.StartsWith("_Credentials"));
        var legacy = package.Items.Single(i => i.Entry.Name == "SRV-AD07");
        Assert.Equal(ImportKind.LegacyPsm, legacy.Kind);
        var psm = Assert.IsType<ConnectionEntry>(legacy.Entry);
        Assert.Equal("SUPADM001", psm.Account);
        Assert.Equal("srv-ad07.corp.example", psm.TargetAddress);
        Assert.Equal("c-admin", legacy.CredentialKey);
        Assert.Contains(package.PsmServers, s => s.Host == "psm01.corp.example");

        var direct = package.Items.Single(i => i.Entry.Name == "SRV-NPS01");
        Assert.Equal(ImportKind.RdpDirect, direct.Kind);
        Assert.Equal("c-nps", direct.CredentialKey);

        Assert.Equal(2, package.CredentialCount);
        Assert.Equal(2, package.SessionCount);
        Assert.Equal(2, package.DatabasePaths().Count);
    }

    [Fact]
    public void Apply_CreatesBasesAndIdentifiants()
    {
        var package = RdmFormat.Read(Xml, "x.rdm");
        var settings = new UserSettings();
        settings.EnsureDatabase(@"\\partage.corp.example\equipe\ad.kdbx", "Équipe AD");
        var data = new DataFile();
        var options = new ImportOptions { Settings = settings };
        options.DatabasePaths[KeePassDatabase.NormalizePath(@"D:\KeePass\nps.kdbx")] = @"E:\mes\nps.kdbx";

        var result = ImportPlanner.Apply(data, package, options, Array.Empty<Platform>());

        Assert.Equal(2, result.Added);
        Assert.Equal(2, result.CredentialsAdded);
        Assert.Equal(1, result.DatabasesAdded);
        Assert.Contains(settings.KeePassDatabases, d => d.Path == @"E:\mes\nps.kdbx");
        var admin = settings.KeePassCredentials.Single(c => c.Name == "AD – admin");
        Assert.Equal(KeePassCredentialMode.Entry, admin.Mode);
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", admin.Entries[0].Uuid);
        Assert.Equal(KeePassCredentialMode.List, settings.KeePassCredentials.Single(c => c.Name == "NPS – local").Mode);

        // The PSM login is never put on the entry (no platform here to receive it).
        var psm = data.Entries.OfType<ConnectionEntry>().Single();
        Assert.Null(psm.PsmCredentialId);
        var rdp = data.Entries.OfType<RdpEntry>().Single();
        Assert.Equal(CredentialMode.KeePass, rdp.Credentials.Mode);
        Assert.NotNull(settings.FindCredential(rdp.Credentials.KeePassCredentialId));
        Assert.DoesNotContain(data.Entries, e => e.Name.StartsWith("_Credentials"));

        // Same file again: the Identifiants exist, nothing is duplicated.
        Assert.Equal(ImportState.Exists, ImportPlanner.Preview(data, package, options, Array.Empty<Platform>())[package.Items.First(i => i.Credential?.Key == "c-admin").Entry.Id]);
    }

    [Fact]
    public void Apply_PsmCredentialBecomesLoginOfTheOnlyPlatform()
    {
        var package = RdmFormat.Read(Xml, "x.rdm");
        var settings = new UserSettings();
        var data = new DataFile();
        var platform = new Platform { Id = "psm-unique", Name = "PSM", PsmHost = "psm-autre.corp.example" };
        var options = new ImportOptions { Settings = settings };
        foreach (var server in package.PsmServers)
        {
            // Unknown PSM host: still the only platform.
            options.ServerPlatforms[server.Key] = ImportPlanner.MatchPlatform(server, new[] { platform });
        }

        var result = ImportPlanner.Apply(data, package, options, new[] { platform });

        var admin = settings.KeePassCredentials.Single(c => c.Name == "AD – admin");
        Assert.Equal(1, result.PlatformLoginsSet);
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("psm-unique"));
        Assert.Equal(admin.Id, settings.PlatformKeePassCredentials["psm-unique"]);
        var psm = data.Entries.OfType<ConnectionEntry>().Single();
        Assert.Equal("psm-unique", psm.PlatformId);
        Assert.Null(psm.PsmCredentialId);
    }

    [Fact]
    public void Apply_KeepsTheLoginAlreadySetOnThePlatform()
    {
        var package = RdmFormat.Read(Xml, "x.rdm");
        var settings = new UserSettings();
        settings.SetLoginMode("psm-unique", PsmLoginMode.Manual, manualLogin: "jdupont");
        var platform = new Platform { Id = "psm-unique", Name = "PSM" };
        var options = new ImportOptions { Settings = settings };

        var result = ImportPlanner.Apply(new DataFile(), package, options, new[] { platform });

        Assert.Equal(0, result.PlatformLoginsSet);
        Assert.Equal(PsmLoginMode.Manual, settings.LoginModeOf("psm-unique"));
    }

    [Theory]
    [InlineData("psm /u A /a b.corp /c PSM-RDP", "A", "b.corp", "PSM-RDP")]
    [InlineData("\"C:\\PSM\\psm.exe\" /c PSM-SSH /a \"b c\" /u A", "A", "b c", "PSM-SSH")]
    public void ParsePsmShell_ReadsArguments(string shell, string user, string address, string component) =>
        Assert.Equal((user, address, component), RdmFormat.ParsePsmShell(shell));

    [Fact]
    public void ParsePsmShell_IgnoresOtherShells() => Assert.Null(RdmFormat.ParsePsmShell("explorer.exe"));
}
