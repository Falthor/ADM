using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Models;
using Adm.Core.Psm;
using Adm.Core.Storage;

namespace Adm.Core.Tests;

internal static class Sample
{
    public static readonly Platform Paris = new() { Id = "psm-paris", Name = "PSM Interne – Paris", PsmHost = "psm-paris.corp.local" };
    public static readonly Platform Lyon = new() { Id = "psm-lyon", Name = "PSM Interne – Lyon", PsmHost = "psm-lyon.corp.local", RdpPort = 3390 };

    /// <summary>Production (Paris, $DOMAINE$) > Windows ($SUPPORT_WIN$) > SRV-AD01.</summary>
    public static (Workspace Workspace, FolderEntry Production, FolderEntry Windows, ConnectionEntry Server) Build()
    {
        var production = new FolderEntry { Name = "Production", PlatformId = "psm-paris" };
        production.Variables["DOMAINE"] = "corp.local";
        var windows = new FolderEntry { Name = "Windows", ParentId = production.Id };
        windows.Variables["SUPPORT_WIN"] = "sup_win_admin";
        var server = new ConnectionEntry { Name = "SRV-AD01", ParentId = windows.Id, Account = "$SUPPORT_WIN$", TargetAddress = "srv-ad01.$DOMAINE$" };

        var data = new DataFile { Entries = { production, windows, server } };
        var config = new ItConfig { Platforms = { Paris, Lyon } };
        return (new Workspace(data, config, "jdupont"), production, windows, server);
    }
}

public class PsmCommandBuilderTests
{
    [Fact]
    public void StartProgram_QuotesValuesWithSpaces()
    {
        Assert.Equal("psm /u \"support admin\" /a srv01 /c PSM-RDP", PsmCommandBuilder.BuildStartProgram("support admin", "srv01", "PSM-RDP"));
    }

    [Fact]
    public void StartProgram_RequiresTarget()
    {
        Assert.Throws<ArgumentException>(() => PsmCommandBuilder.BuildStartProgram("a", "", "PSM-RDP"));
    }
}

public class WorkspaceTests
{
    [Fact]
    public void Resolve_ExpandsVariablesAndInheritsPlatform()
    {
        var (workspace, _, _, server) = Sample.Build();
        var resolved = workspace.Resolve(server);

        Assert.True(resolved.IsValid, string.Join("; ", resolved.Problems));
        Assert.Same(Sample.Paris, resolved.Platform);
        Assert.Equal("sup_win_admin", resolved.Account);
        Assert.Equal("srv-ad01.corp.local", resolved.TargetAddress);
    }

    [Fact]
    public void EntryPlatform_OverridesFolder()
    {
        var (workspace, _, _, server) = Sample.Build();
        server.PlatformId = "psm-lyon";
        Assert.Same(Sample.Lyon, workspace.Resolve(server).Platform);
    }

    [Fact]
    public void InheritedPlatform_NamesTheFolder()
    {
        var (workspace, production, windows, _) = Sample.Build();
        var (platform, from) = workspace.InheritedPlatform(windows.Id);
        Assert.Same(Sample.Paris, platform);
        Assert.Same(production, from);
    }

    [Fact]
    public void Resolve_ReportsMissingPlatformAndVariables()
    {
        var (workspace, production, _, server) = Sample.Build();
        production.PlatformId = null;
        server.Account = "$INCONNU$";

        var resolved = workspace.Resolve(server);
        Assert.False(resolved.IsValid);
        Assert.Contains(resolved.Problems, p => p.Contains("Aucune plateforme"));
        Assert.Contains(resolved.Problems, p => p.Contains("$INCONNU$"));
    }

    [Fact]
    public void ClosestVariableWins_AndUserIsBuiltIn()
    {
        var (workspace, _, windows, _) = Sample.Build();
        windows.Variables["DOMAINE"] = "win.corp.local";

        var variables = workspace.VisibleVariables(windows.Id);
        Assert.Equal("win.corp.local", variables.Single(v => v.Name == "DOMAINE").Value);
        Assert.Equal("Windows", variables.Single(v => v.Name == "DOMAINE").DefinedIn);
        Assert.Equal("jdupont", variables.Single(v => v.Name == "USER").Value);
    }

    [Fact]
    public void UserVariables_AreVisibleEverywhere_AndFoldersOverrideThem()
    {
        var (workspace, _, windows, server) = Sample.Build();
        windows.Variables.Clear();
        workspace.Data.Variables.Add(new UserVariable { Name = "SUPPORT_WIN", Value = "sup_jdupont_win" });

        var variable = workspace.VisibleVariables(windows.Id).Single(v => v.Name == "SUPPORT_WIN");
        Assert.Equal(Workspace.SettingsOrigin, variable.DefinedIn);
        Assert.Equal("sup_jdupont_win", workspace.Resolve(server).Account);

        windows.Variables["SUPPORT_WIN"] = "sup_dossier";
        Assert.Equal("sup_dossier", workspace.Resolve(server).Account);
    }

    [Fact]
    public void Protocol_GivesConnectionComponent()
    {
        Assert.Equal("PSM-RDP", new ConnectionEntry().ConnectionComponent);
        Assert.Equal("PSM-SSH", new ConnectionEntry { Protocol = ConnectionProtocol.Ssh }.ConnectionComponent);
        Assert.Equal(ConnectionProtocol.Ssh, ConnectionComponents.ProtocolOf("PSM-SSH"));
    }

    [Fact]
    public void Remove_FolderTakesChildren()
    {
        var (workspace, production, _, _) = Sample.Build();
        Assert.Equal(3, workspace.Remove(production));
        Assert.Empty(workspace.Data.Entries);
    }

    [Fact]
    public void IsSelfOrDescendant_PreventsMovingAFolderIntoItself()
    {
        var (workspace, production, windows, _) = Sample.Build();
        Assert.True(workspace.IsSelfOrDescendant(windows.Id, production));
        Assert.False(workspace.IsSelfOrDescendant(production.Id, windows));
    }

    [Fact]
    public void FolderPath_JoinsNames()
    {
        var (workspace, _, windows, _) = Sample.Build();
        Assert.Equal("Production\\Windows", workspace.FolderPath(windows.Id));
    }
}

public class TemplateTests
{
    [Fact]
    public void CreateEntry_FillsPatternAndAsksAccountWhenTemplateHasNone()
    {
        var template = new EntryTemplate { Name = "Windows – PSM Paris", PlatformId = "psm-paris", AddressPattern = "<serveur>.$DOMAINE$", Account = null };
        var entry = template.CreateEntry("SRV-APP04", "srv-app04", "$SUPPORT_SQL$", parentId: null);

        Assert.Equal("srv-app04.$DOMAINE$", entry.TargetAddress);
        Assert.Equal("$SUPPORT_SQL$", entry.Account);
        Assert.Equal("psm-paris", entry.PlatformId);
        Assert.Equal(template.Id, entry.TemplateId);
    }

    [Fact]
    public void CreateEntry_CopiesOptions()
    {
        var template = new EntryTemplate { Options = new RdpOptions { StartFullScreen = true } };
        var entry = template.CreateEntry("x", "x", null, null);
        template.Options.StartFullScreen = false;
        Assert.True(entry.Options.StartFullScreen);
    }
}

public class RdpSessionSettingsTests
{
    [Fact]
    public void ForPsm_UsesPlatformHostAndComponent()
    {
        var (workspace, _, _, server) = Sample.Build();
        server.Protocol = ConnectionProtocol.Ssh;
        var settings = RdpSessionSettings.ForPsm(workspace.Resolve(server), new PsmCredential("jdupont", "secret"));

        Assert.Equal("psm-paris.corp.local", settings.Server);
        Assert.Equal("psm /u sup_win_admin /a srv-ad01.corp.local /c PSM-SSH", settings.StartProgram);
        Assert.DoesNotContain("secret", settings.ToString());
    }
}

public class StorageTests
{
    [Fact]
    public void EntryStore_RoundTripsFoldersConnectionsAndTemplates()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var (workspace, _, windows, _) = Sample.Build();
            workspace.Data.Templates.Add(new EntryTemplate { Name = "Modèle", PlatformId = "psm-paris" });
            workspace.Data.Variables.Add(new UserVariable { Name = "SUPPORT_SQL", Value = "sup_sql" });
            var store = new EntryStore(path);
            store.Save(workspace.Data);
            store.Save(store.Load()); // second save exercises File.Replace

            var loaded = store.Load();
            var folder = Assert.IsType<FolderEntry>(loaded.Entries[1]);
            Assert.Equal("sup_win_admin", folder.Variables["support_win"]);
            Assert.IsType<ConnectionEntry>(loaded.Entries[2]);
            Assert.Equal(windows.Id, loaded.Entries[2].ParentId);
            Assert.Equal("Modèle", loaded.Templates.Single().Name);
            Assert.Equal("sup_sql", loaded.Variables.Single().Value);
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

    [Fact]
    public void ItConfig_ReadsPlatforms_AndIgnoresOldTemplates()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            File.WriteAllText(path, """
                {
                  "platforms": [ { "id": "psm-paris", "name": "PSM Interne – Paris", "kind": "onPrem", "psmHost": "psm.corp.local" } ],
                  "templates": [ { "name": "Contrôleur de domaine", "platformId": "psm-paris", "account": "sup_ad_admin" } ]
                }
                """);
            var config = ItConfigStore.Load(path);
            Assert.Equal("psm.corp.local", config.Platforms.Single().PsmHost);
        }
        finally
        {
            File.Delete(path);
        }
    }
}

public class TemplateFileTests
{
    [Fact]
    public void ExportImport_GivesANewPersonalTemplate()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".admtemplate.json");
        try
        {
            var original = new EntryTemplate { Name = "Windows – PSM Paris", PlatformId = "psm-paris", Account = null };
            TemplateFile.Write(path, original);
            var imported = TemplateFile.Read(path);

            Assert.Equal("Windows – PSM Paris", imported.Name);
            Assert.Null(imported.Account);
            Assert.NotEqual(original.Id, imported.Id);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
