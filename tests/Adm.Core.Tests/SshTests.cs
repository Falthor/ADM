using Adm.Core.Models;
using Adm.Core.Ssh;
using Xunit;

namespace Adm.Core.Tests;

public class SshTests
{
    private static (Workspace Workspace, FolderEntry Site, ConnectionEntry Ssh, ConnectionEntry Rdp) Build(string psmpHost = "psmp.corp.example")
    {
        var config = new ItConfig { Platforms = { new Platform { Id = "p", Name = "PSM", PsmHost = "psm.corp.example", PsmpHost = psmpHost } } };
        var site = new FolderEntry { Name = "Lyon", FolderType = FolderType.Site, PlatformId = "p", SshAccount = "lin_ops#067890_D", SupportAccount = "SUPADM01" };
        var ssh = new ConnectionEntry { Name = "srvlnx-db01", ParentId = site.Id, Protocol = ConnectionProtocol.Ssh, TargetAddress = "$NAME$.corp.example" };
        var rdp = new ConnectionEntry { Name = "SRVDC01", ParentId = site.Id, TargetAddress = "srvdc01.corp.example" };
        return (new Workspace(new DataFile { Entries = { site, ssh, rdp } }, config, "user"), site, ssh, rdp);
    }

    [Fact]
    public void EmptyAccount_InheritsTheFolderAccountOfItsSystem()
    {
        var (workspace, site, ssh, rdp) = Build();

        var linux = workspace.Resolve(ssh);
        var windows = workspace.Resolve(rdp);

        Assert.True(linux.IsValid);
        Assert.Equal("lin_ops#067890_D", linux.Account);
        Assert.Equal("067890_D", linux.AccountAddress);
        Assert.Same(site, linux.AccountFrom);
        Assert.True(linux.UsesPsmp);
        Assert.Equal("SUPADM01", windows.Account);
        Assert.False(windows.UsesPsmp);
    }

    [Fact]
    public void OwnAccount_WinsOverTheFolder()
    {
        var (workspace, _, ssh, _) = Build();
        ssh.Account = "app_adm#012345_P";

        var resolved = workspace.Resolve(ssh);

        Assert.Equal("app_adm#012345_P", resolved.Account);
        Assert.Null(resolved.AccountFrom);
    }

    [Fact]
    public void NoAccountAnywhere_IsAProblem()
    {
        var (workspace, site, ssh, _) = Build();
        site.SshAccount = string.Empty;

        Assert.False(workspace.Resolve(ssh).IsValid);
    }

    [Fact]
    public void NoPsmp_LinuxCannotConnect()
    {
        var (workspace, _, ssh, _) = Build(psmpHost: string.Empty);

        var resolved = workspace.Resolve(ssh);
        Assert.False(resolved.UsesPsmp);
        Assert.False(resolved.IsValid);
    }

    [Fact]
    public void Linux_IgnoresThePlatformOfTheEntryAndFolder()
    {
        var (workspace, site, ssh, rdp) = Build();
        ssh.PlatformId = "unknown";

        var resolved = workspace.Resolve(ssh);
        Assert.True(resolved.IsValid);
        Assert.Equal(PlatformKind.Psmp, resolved.Platform?.Kind);
        Assert.Equal("p", workspace.Resolve(rdp).Platform?.Id);
    }

    [Fact]
    public void Target_IsLoginAccountServerOnThePsmp()
    {
        var (workspace, _, ssh, _) = Build();

        var target = PsmpTarget.For(workspace.Resolve(ssh), "U12345-ADM");

        Assert.Equal("psmp.corp.example", target.Host);
        Assert.Equal(22, target.Port);
        Assert.Equal("U12345-ADM@lin_ops#067890_D@srvlnx-db01.corp.example", target.UserName);
        Assert.Equal("U12345-ADM@lin_ops#067890_D@srvlnx-db01.corp.example@psmp.corp.example", target.Display);
    }

    [Fact]
    public void MfaKey_ReadsTheFormatsAndTheExpiry()
    {
        const string body = """
            {"value":[{"format":"OpenSSH","privateKey":"-----BEGIN OPENSSH PRIVATE KEY-----\r\nAAAA\r\n-----END OPENSSH PRIVATE KEY-----","keyAlg":"RSA"},
                      {"format":"PEM","privateKey":"-----BEGIN RSA PRIVATE KEY-----\nBBBB\n-----END RSA PRIVATE KEY-----","keyAlg":"RSA"}],
             "creationTime":1765390000,"expirationTime":1765418800}
            """;

        var key = MfaSshKey.Parse(body);

        Assert.Equal(2, key.PrivateKeys.Count);
        Assert.DoesNotContain("\r", key.PrivateKeys["OpenSSH"]);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765418800), key.ExpiresAt);
        Assert.False(key.IsExpired(DateTimeOffset.FromUnixTimeSeconds(1765390000)));
        Assert.True(key.IsExpired(DateTimeOffset.FromUnixTimeSeconds(1765418800)));
    }

    [Fact]
    public void MfaKey_WithoutKey_Throws()
    {
        Assert.Throws<Adm.Core.Pvwa.PvwaException>(() => MfaSshKey.Parse("""{"value":[]}"""));
    }

    [Fact]
    public void FolderAccounts_AreSavedAndCloned()
    {
        var (workspace, site, _, _) = Build();

        var json = System.Text.Json.JsonSerializer.Serialize<Entry>(site);
        var back = (FolderEntry)System.Text.Json.JsonSerializer.Deserialize<Entry>(json)!;

        Assert.Equal("lin_ops#067890_D", back.SshAccount);
        Assert.Equal("SUPADM01", back.SupportAccount);
        Assert.NotNull(workspace);
    }

    [Theory]
    [InlineData("lin_ops#049270_P", true)]
    [InlineData(" lin_ops#049270_P ", true)]
    [InlineData("lin_ops 049270_P", false)]
    [InlineData("lin_ops#0492 70_P", false)]
    [InlineData("lin_ops", false)]
    [InlineData("lin_ops#", false)]
    [InlineData("#049270_P", false)]
    [InlineData("lin_ops#a#b", false)]
    [InlineData("u@lin_ops#049270_P", false)]
    public void SshAccount_Format(string account, bool valid)
    {
        Assert.Equal(valid, PsmpTarget.IsValidAccount(account));
    }

    private static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public void AccountVariables_AreSplitBySystem()
    {
        var data = new DataFile();
        data.Variables.Add(new UserVariable { Name = "SUP", Value = "SUPADM01" });
        data.Variables.Add(new UserVariable { Name = "LIN", Value = "lin_ops#012345_P", System = VariableSystem.Linux });
        var workspace = new Workspace(data, new ItConfig(), "user");

        Assert.Equal(new[] { "$SUP$" }, workspace.AccountVariables(VariableSystem.Windows).Select(v => v.Token));
        Assert.Equal(new[] { "$LIN$" }, workspace.AccountVariables(VariableSystem.Linux).Select(v => v.Token));

        var json = System.Text.Json.JsonSerializer.Serialize(data.Variables[1], Options);
        Assert.Contains("\"linux\"", json);
        var old = System.Text.Json.JsonSerializer.Deserialize<UserVariable>("""{"name":"X","value":"Y"}""", Options)!;
        Assert.Equal(VariableSystem.Windows, old.System);
    }

    [Fact]
    public void Colors_FollowModeAndFolders()
    {
        var root = new FolderEntry { Name = "Root", TabColorMode = ColorMode.Custom, TabColor = "#E81123", TextColorMode = ColorMode.Automatic };
        var sub = new FolderEntry { Name = "Sub", ParentId = root.Id, TabColorMode = ColorMode.Inherited, TextColorMode = ColorMode.Custom, TextColor = "#FF8C00" };
        var entry = new RdpEntry { Name = "srv", ParentId = sub.Id, TabColorMode = ColorMode.Inherited, TextColorMode = ColorMode.Inherited };
        var alone = new RdpEntry { Name = "top", TabColorMode = ColorMode.Inherited };
        var workspace = new Workspace(new DataFile { Entries = { root, sub, entry, alone } }, new ItConfig(), "user");

        Assert.Equal("#E81123", workspace.EffectiveTabColor(entry));
        Assert.Equal("#FF8C00", workspace.EffectiveTextColor(entry));
        Assert.Null(workspace.EffectiveTextColor(root));
        Assert.Null(workspace.EffectiveTabColor(alone));
        entry.TabColorMode = ColorMode.Automatic;
        Assert.Null(workspace.EffectiveTabColor(entry));
    }

    [Fact]
    public void KeyEnd_ShowsTheDayWhenNotToday()
    {
        var now = new DateTimeOffset(2026, 12, 10, 23, 1, 0, TimeSpan.FromHours(1));
        Assert.Equal("23:30", MfaSshKey.WhenText(now.AddMinutes(29), now));
        Assert.Contains("23:01", MfaSshKey.WhenText(now.AddDays(1), now));
        Assert.NotEqual("23:01", MfaSshKey.WhenText(now.AddDays(1), now));
        Assert.Equal("12/12 23:01", MfaSshKey.WhenText(now.AddDays(2), now));
    }

    [Fact]
    public void PsmpDuplicateMessage_NamesTheAccount()
    {
        var text = PsmpSession.ExplainServerMessage("Failed to obtain account. Too many password objects matching query were found", "U1-ADM@lin_ops#012345_P@srv.corp.example");
        Assert.Contains("lin_ops#012345_P", text);
        Assert.Contains("Too many password objects", text);
    }
}

public class ApplicationFolderTests
{
    [Fact]
    public void CustomerFolders_LoadAsApplication_AndOldVariablesStillWork()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var app = new FolderEntry { Name = "App 012345", FolderType = FolderType.Application };
            var entry = new ConnectionEntry { Name = "srv01", ParentId = app.Id };
            var store = new Adm.Core.Storage.EntryStore(path);
            store.Save(new DataFile { Entries = { app, entry } });
            var text = File.ReadAllText(path);
            Assert.Contains("\"application\"", text);

            // A file of an earlier build ("customer") reads as Application.
            File.WriteAllText(path, text.Replace("\"application\"", "\"customer\""));
            var loaded = store.Load();
            var folder = Assert.Single(loaded.Entries.OfType<FolderEntry>());
            Assert.Equal(FolderType.Application, folder.FolderType);

            var workspace = new Workspace(loaded, new ItConfig(), "user");
            Assert.Equal("App 012345", workspace.Expand("$APPLICATION_NAME$", app.Id, out _));
            Assert.Equal("App 012345", workspace.Expand("$CUSTOMER_NAME$", app.Id, out _));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
