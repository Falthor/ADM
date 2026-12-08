using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Storage;

namespace Adm.Core.Tests;

public class RdpEntryTests
{
    private static (Workspace Workspace, FolderEntry Production, FolderEntry Windows, RdpEntry Rdp) Build(CredentialSettings? credentials = null)
    {
        var (workspace, production, windows, _) = Sample.Build();
        var rdp = new RdpEntry
        {
            Name = "SRV-FILE01",
            ParentId = windows.Id,
            Host = "srv-file01.$DOMAINE$",
            Credentials = credentials ?? new CredentialSettings(),
        };
        workspace.Data.Entries.Add(rdp);
        return (workspace, production, windows, rdp);
    }

    [Fact]
    public void Port_IsAlways3389()
    {
        var (workspace, production, _, rdp) = Build(new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = "CORP\\$SUPPORT_WIN$" });
        var resolved = workspace.Resolve(rdp);
        var settings = RdpSessionSettings.ForDirect(resolved, resolved.UserName, "secret");

        Assert.Equal(3389, settings.Port);
        Assert.Equal("srv-file01.corp.local", settings.Server);
        Assert.True(string.IsNullOrEmpty(settings.StartProgram));
    }

    [Fact]
    public void Resolve_LoginPassword_ExpandsVariables()
    {
        var (workspace, _, _, rdp) = Build(new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = "CORP\\$SUPPORT_WIN$" });
        var resolved = workspace.Resolve(rdp);

        Assert.True(resolved.IsValid, string.Join("; ", resolved.Problems));
        Assert.Equal("srv-file01.corp.local", resolved.Host);
        Assert.Equal("CORP\\sup_win_admin", resolved.UserName);
        Assert.Null(resolved.CredentialsFrom);
    }

    [Fact]
    public void Inherited_TakesClosestFolderThatSetsCredentials()
    {
        var (workspace, production, windows, rdp) = Build();
        production.Credentials = new CredentialSettings { Mode = CredentialMode.Personal };
        Assert.Same(production, workspace.InheritedCredentials(rdp.ParentId).From);

        windows.Credentials = new CredentialSettings { Mode = CredentialMode.LoginPassword, UserName = "admin" };
        var resolved = workspace.Resolve(rdp);
        Assert.True(resolved.IsValid, string.Join("; ", resolved.Problems));
        Assert.Same(windows, resolved.CredentialsFrom);
        Assert.Equal("admin", resolved.UserName);

        // A folder left on "inherited" is skipped.
        windows.Credentials = new CredentialSettings { Mode = CredentialMode.Inherited };
        Assert.Same(production, workspace.Resolve(rdp).CredentialsFrom);
    }

    [Fact]
    public void Problems_AreReported()
    {
        var (workspace, _, _, rdp) = Build();
        Assert.NotEmpty(workspace.ProblemsOf(rdp)); // nothing to inherit

        rdp.Credentials = new CredentialSettings { Mode = CredentialMode.KeePass };
        Assert.NotEmpty(workspace.ProblemsOf(rdp)); // no KeePass entry linked

        rdp.Credentials.KeePassEntry = new KeePassEntryRef("0123", "Serveurs/Admin");
        Assert.Empty(workspace.ProblemsOf(rdp));

        rdp.Host = " ";
        Assert.NotEmpty(workspace.ProblemsOf(rdp));

        rdp.Host = "srv";
        rdp.Credentials = new CredentialSettings { Mode = CredentialMode.LoginPassword };
        Assert.NotEmpty(workspace.ProblemsOf(rdp)); // empty login
    }

    [Fact]
    public void EntryStore_RoundTripsRdpEntriesAndFolderCredentials()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var (workspace, _, windows, rdp) = Build(new CredentialSettings
            {
                Mode = CredentialMode.LoginPassword,
                UserName = "admin",
                ProtectedPassword = "dpapi:AAAA",
            });
            rdp.IsFavorite = true;
            windows.Credentials = new CredentialSettings { Mode = CredentialMode.KeePass, KeePassEntry = new KeePassEntryRef("u1", "Root/Admin") };
            var store = new EntryStore(path);
            store.Save(workspace.Data);

            Assert.DoesNotContain("\"Port\"", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
            var loaded = store.Load();
            var loadedRdp = Assert.IsType<RdpEntry>(loaded.Entries.Single(e => e.Id == rdp.Id));
            Assert.Equal("srv-file01.$DOMAINE$", loadedRdp.Host);
            Assert.Equal(CredentialMode.LoginPassword, loadedRdp.Credentials.Mode);
            Assert.Equal("dpapi:AAAA", loadedRdp.Credentials.ProtectedPassword);
            Assert.True(loadedRdp.IsFavorite);
            var loadedWindows = Assert.IsType<FolderEntry>(loaded.Entries.Single(e => e.Id == windows.Id));
            Assert.Equal("u1", loadedWindows.Credentials!.KeePassEntry!.Uuid);
            Assert.Null(Assert.IsType<FolderEntry>(loaded.Entries[0]).Credentials);
        }
        finally
        {
            foreach (var f in new[] { path, path + ".bak" }) File.Delete(f);
        }
    }
}
