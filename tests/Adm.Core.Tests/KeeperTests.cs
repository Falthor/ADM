using System.Text;
using System.Text.Json;
using Adm.Core.KeePass;
using Adm.Core.Keeper;
using Adm.Core.Models;
using Adm.Core.Storage;
using Xunit;

namespace Adm.Core.Tests;

public class KeeperTests
{
    [Fact]
    public void Tree_FoldersUnderMyVault_RecordsInEachOfTheirFolders()
    {
        var folders = new[]
        {
            new KeeperFolderInfo("F1", string.Empty, "PSM (partagé)"),
            new KeeperFolderInfo("F2", "F1", "Prod"),
            new KeeperFolderInfo("F3", "unknown-parent", "Perso"),
        };
        var records = new[]
        {
            new KeeperRecordInfo("R1", "Login PSM Production", "jdupont", new[] { "F2" }),
            new KeeperRecordInfo("R2", "Root record", "root", Array.Empty<string>()),
            new KeeperRecordInfo("R3", "In two folders", "two", new[] { "F1", "F3" }),
        };

        var tree = KeeperVaultTree.Build("Mon coffre", folders, records);

        Assert.Single(tree.Databases);
        Assert.Equal("Mon coffre", tree.Databases.Single().Name);
        Assert.Equal(KeeperVaultTree.RootId, tree.Groups.Single(g => g.Id == "F3").ParentId);
        Assert.Equal(@"PSM (partagé)\Prod\Login PSM Production", tree.PathOf(tree.Entries.Single(e => e.Uuid == "R1")));
        Assert.Equal("Root record", tree.PathOf(tree.Entries.Single(e => e.Uuid == "R2")));
        Assert.Equal(2, tree.Entries.Count(e => e.Uuid == "R3"));
        Assert.Contains(@"PSM (partagé)\Prod", tree.GroupPaths());

        var sub = tree.Subtree(@"PSM (partagé)\Prod");
        Assert.Equal("R1", sub.Entries.Single().Uuid);
        Assert.Equal("jdupont", sub.Entries.Single().UserName);
    }

    [Fact]
    public void Platform_LinkedToKeeperIdentifiants_IsKeeperMode()
    {
        var settings = new UserSettings();
        var keeper = new KeePassCredential { DatabaseId = UserSettings.KeeperVaultId, Name = "PSM Prod", Entries = { new KeePassEntryRef("R1", "PSM\\Login") } };
        var keePass = new KeePassCredential { DatabaseId = "db", Name = "KeePass" };
        settings.KeeperCredentials.Add(keeper);
        settings.KeePassCredentials.Add(keePass);

        settings.SetLoginMode("win", PsmLoginMode.Keeper, keeper.Id);
        settings.SetLoginMode("lin", PsmLoginMode.KeePass, keePass.Id);

        Assert.Equal(PsmLoginMode.Keeper, settings.LoginModeOf("win"));
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("lin"));
        Assert.Same(keeper, settings.FindAnyCredential(keeper.Id));
        Assert.Null(settings.FindCredential(keeper.Id));

        var copy = settings.Clone();
        Assert.Equal(PsmLoginMode.Keeper, copy.LoginModeOf("win"));
        Assert.NotSame(settings.KeeperCredentials[0], copy.KeeperCredentials[0]);

        settings.KeeperCredentials.Clear();
        settings.UnlinkMissingCredentials();
        Assert.Equal(PsmLoginMode.None, settings.LoginModeOf("win"));
        Assert.Equal(PsmLoginMode.KeePass, settings.LoginModeOf("lin"));
    }

    [Fact]
    public void Settings_KeeperFieldsSurviveJson()
    {
        var settings = new UserSettings { KeeperEmail = "prenom.nom@example.com" };
        settings.KeeperCredentials.Add(new KeePassCredential { DatabaseId = UserSettings.KeeperVaultId, Name = "Liste", Mode = KeePassCredentialMode.List, GroupPath = "PSM" });

        var json = JsonSerializer.Serialize(settings);
        var back = JsonSerializer.Deserialize<UserSettings>(json)!;

        Assert.Equal("prenom.nom@example.com", back.KeeperEmail);
        Assert.Equal(UserSettings.DefaultKeeperServer, back.KeeperServer);
        Assert.Equal(KeePassCredentialMode.List, back.KeeperCredentials.Single().Mode);
    }

    [Fact]
    public void AutoColor_FollowsThePlatform_NotALoginSavedOnTheEntry()
    {
        var settings = new UserSettings();
        var keeper = new KeePassCredential { DatabaseId = UserSettings.KeeperVaultId, Name = "PSM" };
        settings.KeeperCredentials.Add(keeper);
        var connection = new ConnectionEntry { Name = "SRV", PlatformId = "psm", PsmCredentialId = keeper.Id };
        var config = new ItConfig();
        config.Platforms.Add(new Platform { Id = "psm", Name = "PSM" });
        var workspace = new Workspace(new DataFile { Entries = { connection } }, config, "user");

        Assert.Equal(AutoColors.KeePass, AutoColors.KeyOf(connection, workspace, settings));
        settings.SetLoginMode("psm", PsmLoginMode.Keeper, keeper.Id);
        Assert.Equal(AutoColors.Keeper, AutoColors.KeyOf(connection, workspace, settings));
    }

    [Fact]
    public void DeviceFile_IsWrittenProtected_AndUnreadableCountsAsEmpty()
    {
        var path = Path.Combine(Path.GetTempPath(), "adm-keeper-" + Guid.NewGuid().ToString("N"), "device.dat");
        static byte[] Flip(byte[] data) => data.Select(b => (byte)(b ^ 0x5A)).ToArray();
        var loader = new ProtectedConfigurationLoader(path, Flip, Flip);

        loader.StoreJson(Encoding.UTF8.GetBytes("{\"users\":[]}"));
        Assert.NotEqual("{\"users\":[]}", File.ReadAllText(path));
        Assert.Equal("{\"users\":[]}", Encoding.UTF8.GetString(loader.LoadJson()!));

        var other = new ProtectedConfigurationLoader(path, Flip, _ => null);
        Assert.Null(other.LoadJson());

        loader.Delete();
        Assert.False(File.Exists(path));
        Assert.Null(loader.LoadJson());
    }
}
