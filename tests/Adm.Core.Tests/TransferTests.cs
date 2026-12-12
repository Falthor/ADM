using System.IO.Compression;
using Adm.Core.Models;
using Adm.Core.Transfer;

namespace Adm.Core.Tests;

public class TransferTests
{
    /// <summary>Shaped like a real RDM export: a Domain folder, a CyberArk PSM server, PSM entries using $NAME$ and a personal variable.</summary>
    private const string RdmSample = """
        <?xml version="1.0"?>
        <ArrayOfConnection>
          <Connection>
            <ActiveDirectoryConsole />
            <GroupDetails><GroupType>Domain</GroupType></GroupDetails>
            <ConnectionType>Group</ConnectionType>
            <Group>Windows\CoreIT\siege.corp.intra</Group>
            <ID>6b33acf1-9412-4f03-925e-42ce3ad2b11c</ID>
            <Name>siege.corp.intra</Name>
          </Connection>
          <Connection>
            <ConnectionType>Group</ConnectionType>
            <Group>Windows</Group>
            <Name>Windows</Name>
          </Connection>
          <Connection>
            <CyberArkPSM>
              <Component>PSM-RDP</Component>
              <ComponentList />
              <CyberArkJumpConnectionID>880fed40-e46e-44f1-adae-18162a711274</CyberArkJumpConnectionID>
              <Host>$NAME$.$DOMAIN_NAME$</Host>
              <PrivilegedAccount>$MYSUPPORT$@$DOMAIN_NAME$</PrivilegedAccount>
            </CyberArkPSM>
            <ConnectionType>CyberArkPSM</ConnectionType>
            <Group>Windows\CoreIT\siege.corp.intra</Group>
            <ID>b9cc48d6-f333-4ab1-b4d7-4e4684741058</ID>
            <Name>MQS2</Name>
            <OpenEmbedded>true</OpenEmbedded>
          </Connection>
          <Connection>
            <CyberArkPSM>
              <Component>PSM-VSPHERE</Component>
              <CyberArkJumpConnectionID>880fed40-e46e-44f1-adae-18162a711274</CyberArkJumpConnectionID>
              <Host>vcenter01</Host>
            </CyberArkPSM>
            <ConnectionType>CyberArkPSM</ConnectionType>
            <Group>Windows\CoreIT\siege.corp.intra</Group>
            <Name>VCENTER</Name>
          </Connection>
          <Connection>
            <ConnectionType>SSHShell</ConnectionType>
            <Name>switch01</Name>
          </Connection>
          <Connection>
            <CyberArkPSM>
              <ComponentList><string>PSM-RDP</string><string>PSM-SSH</string><string>PSM-TOAD</string></ComponentList>
              <CyberArkServer>psm-paris.corp.local</CyberArkServer>
              <UseMyAccountSettings>true</UseMyAccountSettings>
            </CyberArkPSM>
            <ConnectionType>CyberArkJump</ConnectionType>
            <CredentialConnectionID>79262180-1320-42e0-8389-143657681dd4</CredentialConnectionID>
            <Group>CyberArk</Group>
            <ID>880fed40-e46e-44f1-adae-18162a711274</ID>
            <Name>PSM_SERVER_PARIS</Name>
          </Connection>
        </ArrayOfConnection>
        """;

    [Fact]
    public void Rdm_ReadsFoldersByPath_PsmEntries_AndServers()
    {
        var package = RdmFormat.Read(RdmSample, "test.rdm");

        var folders = package.Items.Where(i => i.IsFolder).Select(i => (FolderEntry)i.Entry).ToList();
        Assert.Equal(new[] { "Windows", "CoreIT", "siege.corp.intra" }, folders.Select(f => f.Name));
        Assert.Equal(FolderType.Domain, folders[2].FolderType);
        Assert.Equal(folders[1].Id, folders[2].ParentId);

        var mqs = package.Items.Single(i => i.Entry.Name == "MQS2");
        var entry = Assert.IsType<ConnectionEntry>(mqs.Entry);
        Assert.Equal("$NAME$.$DOMAIN_NAME$", entry.TargetAddress);
        Assert.Equal("$MYSUPPORT$@$DOMAIN_NAME$", entry.Account);
        Assert.Equal(folders[2].Id, entry.ParentId);
        Assert.True(mqs.IsSupported);
        Assert.Equal("880fed40-e46e-44f1-adae-18162a711274", mqs.PsmServerKey);

        // PSM-VSPHERE: a vSphere entry.
        var vcenter = package.Items.Single(i => i.Entry.Name == "VCENTER");
        Assert.True(vcenter.IsSupported);
        Assert.Equal(ImportKind.VSphere, vcenter.Kind);
        Assert.Equal(ConnectionProtocol.VSphere, Assert.IsType<ConnectionEntry>(vcenter.Entry).Protocol);
        Assert.False(package.Items.Single(i => i.Entry.Name == "switch01").IsSupported);

        var server = Assert.Single(package.PsmServers);
        Assert.Equal("PSM_SERVER_PARIS", server.Name);
        Assert.Equal("psm-paris", ImportPlanner.MatchPlatform(server, new[] { Sample.Lyon, Sample.Paris }));
    }

    [Fact]
    public void Import_MapsPlatform_CreatesVariables_AndResolvesName()
    {
        var (workspace, _, _, _) = Sample.Build();
        var package = RdmFormat.Read(RdmSample, "test.rdm");
        Assert.Equal(new[] { "MYSUPPORT" }, ImportPlanner.VariablesToFill(workspace.Data, package));

        var options = new ImportOptions();
        options.ServerPlatforms["880fed40-e46e-44f1-adae-18162a711274"] = "psm-paris";
        options.VariableValues["MYSUPPORT"] = "sup_core";
        var states = ImportPlanner.Preview(workspace.Data, package, options, workspace.Platforms);
        Assert.Equal(ImportState.New, states[package.Items.Single(i => i.Entry.Name == "MQS2").Entry.Id]);

        var result = ImportPlanner.Apply(workspace.Data, package, options, workspace.Platforms);

        Assert.Equal(2, result.Added); // MQS2 and the vSphere entry VCENTER
        Assert.Equal(1, result.Skipped);
        Assert.Equal(ConnectionProtocol.VSphere, workspace.Data.Entries.OfType<ConnectionEntry>().Single(c => c.Name == "VCENTER").Protocol);
        var imported = workspace.Data.Entries.OfType<ConnectionEntry>().Single(c => c.Name == "MQS2");
        Assert.Equal("psm-paris", imported.PlatformId);
        var resolved = workspace.Resolve(imported);
        Assert.True(resolved.IsValid, string.Join(", ", resolved.Problems));
        Assert.Equal("MQS2.siege.corp.intra", resolved.TargetAddress);
        Assert.Equal("sup_core@siege.corp.intra", resolved.Account);
    }

    [Fact]
    public void Rdm_ServerNotInTheFile_StillOffersAPlatformChoice()
    {
        var (workspace, _, _, _) = Sample.Build();
        var withoutServer = System.Text.RegularExpressions.Regex.Replace(
            RdmSample, @"<Connection>(?:(?!</Connection>).)*<ConnectionType>CyberArkJump</ConnectionType>(?:(?!</Connection>).)*</Connection>", string.Empty,
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.DoesNotContain("CyberArkJump<", withoutServer);
        var package = RdmFormat.Read(withoutServer, "dossier.rdm");

        var server = Assert.Single(package.PsmServers);
        Assert.Equal("880fed40-e46e-44f1-adae-18162a711274", server.Key);
        Assert.Contains("880fed40", server.Name);
        Assert.Equal(string.Empty, server.Host);

        var mqs2 = package.Items.Single(i => i.Entry.Name == "MQS2").Entry.Id;
        var options = new ImportOptions();
        Assert.Equal(ImportState.UnknownPlatform, ImportPlanner.Preview(workspace.Data, package, options, workspace.Platforms)[mqs2]);
        options.ServerPlatforms[server.Key] = "psm-paris";
        Assert.Equal(ImportState.New, ImportPlanner.Preview(workspace.Data, package, options, workspace.Platforms)[mqs2]);
    }

    [Fact]
    public void Import_MergesFolders_AndHandlesDuplicates()
    {
        var (workspace, production, windows, server) = Sample.Build();
        var package = new ImportPackage();
        var folder = new FolderEntry { Name = "windows" };
        var copy = new ConnectionEntry { Name = "SRV-AD01", ParentId = folder.Id, Account = "x", TargetAddress = "other" };
        var fresh = new ConnectionEntry { Name = "SRV-NEW", ParentId = folder.Id, Account = "x", TargetAddress = "y" };
        package.Items.AddRange(new[] { new ImportItem(folder), new ImportItem(copy), new ImportItem(fresh) });
        var options = new ImportOptions { DestinationId = production.Id };

        var states = ImportPlanner.Preview(workspace.Data, package, options, workspace.Platforms);
        Assert.Equal(ImportState.Exists, states[copy.Id]);
        Assert.Equal(ImportState.New, states[fresh.Id]);

        var count = workspace.Data.Entries.Count;
        ImportPlanner.Apply(workspace.Data, package, options, workspace.Platforms);
        Assert.Equal(count + 1, workspace.Data.Entries.Count);
        Assert.Equal(windows.Id, workspace.Data.Entries.Single(e => e.Name == "SRV-NEW").ParentId);
        Assert.Equal("srv-ad01.$DOMAINE$", server.TargetAddress);

        options.Duplicates = DuplicateMode.Replace;
        ImportPlanner.Apply(workspace.Data, package, options, workspace.Platforms);
        var replaced = workspace.Data.Entries.OfType<ConnectionEntry>().Single(e => e.Id == server.Id);
        Assert.Equal("other", replaced.TargetAddress);

        options.Duplicates = DuplicateMode.KeepBoth;
        options.Excluded.Add(fresh.Id);
        var result = ImportPlanner.Apply(workspace.Data, package, options, workspace.Platforms);
        Assert.Equal(1, result.Added);
        Assert.Contains(workspace.Data.Entries, e => e.Name.StartsWith("SRV-AD01 (", StringComparison.Ordinal));
    }

    [Fact]
    public void Rdm_WriteThenRead_KeepsTreeAndPlatform()
    {
        var (workspace, production, _, _) = Sample.Build();
        var set = ExportSet.Collect(workspace, ExportScope.Folder, production.Id, withSubFolders: true);
        var xml = RdmFormat.Write(set, workspace);

        var package = RdmFormat.Read(xml, "export.rdm");
        Assert.Equal(new[] { "Production", "Windows" }, package.Items.Where(i => i.IsFolder).Select(i => i.Entry.Name));
        var item = package.Items.Single(i => !i.IsFolder);
        Assert.Equal("$SUPPORT_WIN$", ((ConnectionEntry)item.Entry).Account);
        var server = package.PsmServers.Single(s => s.Key == item.PsmServerKey);
        Assert.Equal("psm-paris", ImportPlanner.MatchPlatform(server, workspace.Platforms));
    }

    [Fact]
    public void Json_PasswordsNeedTheExportPassword_VariablesOptional()
    {
        var (workspace, _, windows, _) = Sample.Build();
        var rdp = new RdpEntry
        {
            Name = "LAB",
            ParentId = windows.Id,
            Host = "lab01",
            Credentials = new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = "admin", ProtectedPassword = "dpapi:secret" },
        };
        workspace.Data.Entries.Add(rdp);
        var set = ExportSet.Collect(workspace, ExportScope.All, null, true);
        string? Unprotect(string value) => value == "dpapi:secret" ? "S3cret!" : null;

        var plain = AdmJsonFormat.Write(set, workspace.Data.Variables, withVariableValues: false, exportPassword: null, Unprotect);
        Assert.DoesNotContain("S3cret", plain);
        Assert.DoesNotContain("dpapi:", plain);
        Assert.DoesNotContain("sup_win_admin", plain);

        var json = AdmJsonFormat.Write(set, workspace.Data.Variables, withVariableValues: true, exportPassword: "export-pass", Unprotect);
        Assert.DoesNotContain("S3cret", json);
        Assert.Contains("sup_win_admin", json);

        var package = AdmJsonFormat.Read(json, "export.json");
        Assert.NotNull(package.Protection);
        Assert.Null(package.Protection!.Open("wrong"));
        Assert.Equal("psm-paris", ImportPlanner.MatchPlatform(package.PsmServers.Single(), workspace.Platforms));

        var target = new DataFile();
        var options = new ImportOptions { ExportPassword = "export-pass", ProtectPassword = p => "dpapi2:" + p };
        options.ServerPlatforms[package.PsmServers[0].Key] = "psm-paris";
        ImportPlanner.Apply(target, package, options, workspace.Platforms);
        var imported = target.Entries.OfType<RdpEntry>().Single();
        Assert.Equal("dpapi2:S3cret!", imported.Credentials.ProtectedPassword);
        Assert.Equal("admin", imported.Credentials.UserName);
        Assert.Equal(new[] { "Production", "Windows", "SRV-AD01", "LAB" }, target.Entries.Select(e => e.Name));
    }

    [Fact]
    public void Csv_ReadsFrenchOrEnglishColumns_AndExcelQuotes()
    {
        const string csv = "﻿Nom;Dossier;Type;Hôte;Plateforme;Compte\r\nSRV-1;Prod\\Win;PSM;srv-1.corp;PSM Interne – Paris;\"sup;admin\"\r\nLAB;Prod;RDP;10.0.0.1;;CORP\\me\r\n";
        var package = CsvFormat.Read(csv, "list.csv");
        Assert.Equal(new[] { "Prod", "Win" }, package.Items.Where(i => i.IsFolder).Select(i => i.Entry.Name));
        var psm = Assert.IsType<ConnectionEntry>(package.Items.Single(i => i.Entry.Name == "SRV-1").Entry);
        Assert.Equal("sup;admin", psm.Account);
        Assert.Equal("psm-paris", ImportPlanner.MatchPlatform(package.PsmServers.Single(), new[] { Sample.Paris }));
        var rdp = Assert.IsType<RdpEntry>(package.Items.Single(i => i.Entry.Name == "LAB").Entry);
        Assert.Equal("CORP\\me", rdp.Credentials.UserName);

        var english = CsvFormat.Read("Name,Host,Platform,Account\nweb01,web01.corp,psm-lyon,root\n", "en.csv");
        Assert.Equal("psm-lyon", ImportPlanner.MatchPlatform(english.PsmServers.Single(), new[] { Sample.Lyon }));
        Assert.Throws<TransferException>(() => CsvFormat.Read("a;b\n1;2\n", "bad.csv"));
    }

    [Fact]
    public void Csv_ExportCanBeImportedBack()
    {
        var (workspace, _, _, _) = Sample.Build();
        var csv = CsvFormat.Write(ExportSet.Collect(workspace, ExportScope.All, null, true), workspace);
        Assert.Contains("srv-ad01.corp.local", csv);
        var package = CsvFormat.Read(csv, "x.csv");
        var entry = Assert.IsType<ConnectionEntry>(package.Items.Single(i => !i.IsFolder).Entry);
        Assert.Equal("srv-ad01.$DOMAINE$", entry.TargetAddress);
        Assert.NotNull(CsvFormat.Read(CsvFormat.Template(), "template.csv"));
    }

    [Fact]
    public void Rdp_PsmFilesBecomePsmEntries_ZipHasOneFilePerSession()
    {
        var package = RdpFileFormat.Read(new[]
        {
            ("SRV-AD01.rdp", "full address:s:psm-paris.corp.local:3389\r\nalternate shell:s:psm /u \"sup admin\" /a srv-ad01.corp.local /c PSM-RDP\r\n"),
            ("lab.rdp", "full address:s:10.0.0.5\r\nusername:s:CORP\\me\r\n"),
        });
        var psm = Assert.IsType<ConnectionEntry>(package.Items[0].Entry);
        Assert.Equal("sup admin", psm.Account);
        Assert.Equal("srv-ad01.corp.local", psm.TargetAddress);
        Assert.Equal("psm-paris", ImportPlanner.MatchPlatform(package.PsmServers.Single(), new[] { Sample.Paris }));
        Assert.Equal("10.0.0.5", Assert.IsType<RdpEntry>(package.Items[1].Entry).Host);

        var (workspace, _, _, _) = Sample.Build();
        using var stream = new MemoryStream();
        RdpFileFormat.WriteZip(ExportSet.Collect(workspace, ExportScope.All, null, true), workspace, stream);
        stream.Position = 0;
        using var zip = new ZipArchive(stream);
        var file = Assert.Single(zip.Entries);
        Assert.Equal("Production/Windows/SRV-AD01.rdp", file.FullName);
        using var reader = new StreamReader(file.Open());
        var text = reader.ReadToEnd();
        Assert.Contains("alternate shell:s:psm /u sup_win_admin /a srv-ad01.corp.local /c PSM-RDP", text);
        Assert.Contains("full address:s:psm-paris.corp.local", text);
    }

    [Fact]
    public void ExportScope_EntryAndFolderWithoutSubFolders()
    {
        var (workspace, production, _, server) = Sample.Build();
        Assert.Equal(new Entry[] { server }, ExportSet.Collect(workspace, ExportScope.Entry, server.Id, false).Entries);
        Assert.Equal(new Entry[] { production }, ExportSet.Collect(workspace, ExportScope.Folder, production.Id, false).Entries);
        Assert.Equal(3, ExportSet.Collect(workspace, ExportScope.Folder, production.Id, true).Entries.Count);
    }

    [Fact]
    public void FolderAccountsBringTheirVariablesToTheImport()
    {
        var folder = new FolderEntry { Name = "corp.example", FolderType = FolderType.Domain, SupportAccount = "$SUPPORT_CORP$", SshAccount = "$LINUX_APP$", VSphereAccount = "$VS_ADMIN$" };
        Assert.Equal(new[] { "SUPPORT_CORP", "LINUX_APP", "VS_ADMIN" }, VariableScanner.UserVariables(new Entry[] { folder }));
    }

    [Fact]
    public void DemoFileOfTheReadmeIsReadable()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "demo", "adm-demo.json");
        var package = AdmJsonFormat.Read(File.ReadAllText(path), "adm-demo.json");
        Assert.True(package.Items.Count > 30);
        Assert.Equal(5, VariableScanner.UserVariables(package.Items.Select(i => i.Entry)).Count);
    }
}
