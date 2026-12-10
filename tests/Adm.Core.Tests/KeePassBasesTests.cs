using Adm.Core.KeePass;
using Adm.Core.Models;
using Xunit;

namespace Adm.Core.Tests;

public class KeePassBasesTests
{
    [Fact]
    public void Migration_MovesSingleBaseAndEntriesIntoIdentifiants()
    {
        var settings = new UserSettings { KeePassPath = @"D:\KeePass\perso.kdbx" };
        settings.PlatformCredentials["win"] = new KeePassEntryRef("AA", @"Plateformes\PSM");
        settings.PlatformKeePassPrompt.Add("lin");
        var rdp = new RdpEntry { Name = "SRV1", Credentials = new CredentialSettings { Mode = CredentialMode.KeePass, KeePassEntry = new KeePassEntryRef("BB", @"Serveurs\admin") } };
        var rdp2 = new RdpEntry { Name = "SRV2", Credentials = new CredentialSettings { Mode = CredentialMode.KeePass, KeePassEntry = new KeePassEntryRef("bb", @"Serveurs\admin") } };
        var data = new DataFile { Entries = { rdp, rdp2 } };
        var platforms = new[] { new Platform { Id = "win", Name = "PSM Windows" }, new Platform { Id = "lin", Name = "PSM Linux" } };

        var (settingsChanged, dataChanged) = KeePassMigration.Migrate(settings, data, platforms);

        Assert.True(settingsChanged);
        Assert.True(dataChanged);
        var database = Assert.Single(settings.KeePassDatabases);
        Assert.Equal("perso", database.Name);
        Assert.Equal(string.Empty, settings.KeePassPath);
        Assert.Empty(settings.PlatformCredentials);
        Assert.Empty(settings.PlatformKeePassPrompt);
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("win"));
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("lin"));
        Assert.Equal(KeePassCredentialMode.List, settings.FindCredential(settings.PlatformKeePassCredentials["lin"])!.Mode);
        Assert.Equal("PSM – PSM Windows", settings.FindCredential(settings.PlatformKeePassCredentials["win"])!.Name);

        // Same KeePass entry in two RDP entries: one Identifiants.
        Assert.Null(rdp.Credentials.KeePassEntry);
        Assert.NotNull(rdp.Credentials.KeePassCredentialId);
        Assert.Equal(rdp.Credentials.KeePassCredentialId, rdp2.Credentials.KeePassCredentialId);
        Assert.Equal(3, settings.KeePassCredentials.Count);

        // Second start: nothing to move.
        Assert.Equal((false, false), KeePassMigration.Migrate(settings, data, platforms));
    }

    [Fact]
    public void EnsureDatabase_SamePathIsReused()
    {
        var settings = new UserSettings();
        var a = settings.EnsureDatabase(@"\\partage.corp.example\equipe\ad.kdbx");
        var b = settings.EnsureDatabase(@"\\PARTAGE.corp.example/equipe/AD.kdbx");
        Assert.Same(a, b);
        var c = settings.EnsureDatabase(@"D:\autre\ad.kdbx");
        Assert.Equal("ad (2)", c.Name);
    }

    [Fact]
    public void Selection_OffersLastUsedFirst()
    {
        var credential = new KeePassCredential
        {
            Mode = KeePassCredentialMode.Selection,
            Entries = { new("A1", @"Support\1"), new("A2", @"Support\2"), new("A3", @"Support\3") },
            LastUsedUuid = "a2",
        };
        Assert.Equal(new[] { "A2", "A1", "A3" }, credential.OrderedEntries().Select(e => e.Uuid));
    }

    [Fact]
    public void Subtree_KeepsOnlyTheGroup()
    {
        var tree = KeePassTree.FromRecords(new[]
        {
            new[] { BridgeProtocol.GroupRecord, "R", "", "nps" },
            new[] { BridgeProtocol.GroupRecord, "G1", "R", "NPS" },
            new[] { BridgeProtocol.GroupRecord, "G2", "G1", "comptes locaux" },
            new[] { BridgeProtocol.GroupRecord, "G3", "R", "Autre" },
            new[] { BridgeProtocol.EntryRecord, "E1", "G2", "local", "admin" },
            new[] { BridgeProtocol.EntryRecord, "E2", "G3", "x", "y" },
        });

        Assert.Equal(new[] { "Autre", "NPS", @"NPS\comptes locaux" }, tree.GroupPaths());
        var sub = tree.Subtree(@"NPS\comptes locaux");
        Assert.Equal("E1", Assert.Single(sub.Entries).Uuid);
        Assert.Single(sub.Databases);
        Assert.Same(tree, tree.Subtree("introuvable"));
    }

    [Fact]
    public void Requests_CarryTheBase()
    {
        var parts = $"GET AB {BridgeProtocol.DatabaseToken(@"D:\a b\é.kdbx")} fr".Split(' ');
        Assert.Equal(@"D:\a b\é.kdbx", BridgeProtocol.DatabaseOf(parts));
        Assert.Equal("fr", BridgeProtocol.LanguageOf(parts));
        Assert.Null(BridgeProtocol.DatabaseOf("GET AB en".Split(' ')));
    }
}
