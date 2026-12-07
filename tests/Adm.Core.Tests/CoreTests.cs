using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Storage;

namespace Adm.Core.Tests;

public class PsmCommandBuilderTests
{
    [Fact]
    public void RdpStartProgram_UsesDefaultComponent()
    {
        var c = new PsmConnectionEntry { TargetAccount = "sup_admin", TargetAddress = "srv01.corp.local" };
        Assert.Equal("psm /u sup_admin /a srv01.corp.local /c PSM-RDP", PsmCommandBuilder.BuildRdpStartProgram(c));
    }

    [Fact]
    public void RdpStartProgram_QuotesValuesWithSpaces()
    {
        var c = new PsmConnectionEntry { TargetAccount = "support admin", TargetAddress = "srv01", ConnectionComponent = "PSM-RDP-Custom" };
        Assert.Equal("psm /u \"support admin\" /a srv01 /c PSM-RDP-Custom", PsmCommandBuilder.BuildRdpStartProgram(c));
    }

    [Fact]
    public void RdpStartProgram_RequiresTarget()
    {
        Assert.Throws<ArgumentException>(() => PsmCommandBuilder.BuildRdpStartProgram(new PsmConnectionEntry { TargetAccount = "a" }));
    }

    [Fact]
    public void PsmpUsername_ChainsVaultUserAccountAndAddress()
    {
        var c = new PsmConnectionEntry { Protocol = ConnectionProtocol.Ssh, TargetAccount = "root", TargetAddress = "lnx01.corp.local" };
        Assert.Equal("jdoe@root@lnx01.corp.local", PsmCommandBuilder.BuildPsmpUsername("jdoe", c));
        Assert.Equal("PSM-SSH", c.EffectiveConnectionComponent);
    }
}

public class StorageTests
{
    [Fact]
    public void EntryStore_RoundTripsPolymorphicEntries()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var psm = new PsmServerEntry { Name = "PSM Prod", Host = "psm.corp.local", KeePassEntryPath = "CyberArk/PSM" };
            var conn = new PsmConnectionEntry { Name = "SRV01", Folder = "Prod\\Windows", PsmServerId = psm.Id, TargetAccount = "sup", TargetAddress = "srv01" };
            var store = new EntryStore(path);
            store.Save(new DataFile { Entries = { psm, conn } });
            store.Save(store.Load()); // second save exercises File.Replace

            var loaded = store.Load();
            var loadedPsm = Assert.IsType<PsmServerEntry>(loaded.Entries[0]);
            var loadedConn = Assert.IsType<PsmConnectionEntry>(loaded.Entries[1]);
            Assert.Equal("psm.corp.local", loadedPsm.Host);
            Assert.Equal(psm.Id, loadedConn.PsmServerId);
            Assert.Equal("Prod\\Windows", loadedConn.Folder);
            Assert.Contains("\"psmConnection\"", File.ReadAllText(path));
        }
        finally
        {
            foreach (var f in new[] { path, path + ".bak" }) File.Delete(f);
        }
    }

    [Fact]
    public void EntryStore_MissingFile_ReturnsEmpty()
    {
        Assert.Empty(new EntryStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")).Load().Entries);
    }
}

public class EntryTreeTests
{
    [Fact]
    public void Build_GroupsByFolderAndFilters()
    {
        var entries = new Entry[]
        {
            new PsmConnectionEntry { Name = "B", Folder = "Prod\\Windows", TargetAddress = "b.corp" },
            new PsmConnectionEntry { Name = "A", Folder = "Prod\\Windows", TargetAddress = "a.corp" },
            new PsmServerEntry { Name = "PSM", Host = "psm" },
        };

        var root = FolderNode.Build(entries);
        Assert.Single(root.Entries);
        var windows = root.Folders.Single().Folders.Single();
        Assert.Equal("Prod\\Windows", windows.Path);
        Assert.Equal(new[] { "A", "B" }, windows.Entries.Select(e => e.Name));

        var filtered = FolderNode.Build(entries, "b.corp");
        Assert.Empty(filtered.Entries);
        Assert.Single(filtered.Folders.Single().Folders.Single().Entries);
    }
}

public class RdpSessionSettingsTests
{
    [Theory]
    [InlineData(ConnectionProtocol.Rdp, "PSM-RDP")]
    [InlineData(ConnectionProtocol.Ssh, "PSM-SSH")]
    public void ForPsm_ConnectsToPsmHostWithComponent(ConnectionProtocol protocol, string component)
    {
        var psm = new PsmServerEntry { Host = "psm.corp.local", RdpPort = 3390 };
        var connection = new PsmConnectionEntry { Protocol = protocol, TargetAccount = "sup", TargetAddress = "srv01.corp.local" };

        var settings = Adm.Core.Psm.RdpSessionSettings.ForPsm(connection, psm, new Adm.Core.KeePass.PsmCredential("jdoe", "secret"));

        Assert.Equal("psm.corp.local", settings.Server);
        Assert.Equal(3390, settings.Port);
        Assert.Equal("jdoe", settings.UserName);
        Assert.Equal($"psm /u sup /a srv01.corp.local /c {component}", settings.StartProgram);
        Assert.DoesNotContain("secret", settings.ToString());
    }
}
