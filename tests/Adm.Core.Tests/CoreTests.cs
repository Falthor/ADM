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

    /// <summary>Production (Paris) > Windows > SRV-AD01, with user variables $DOMAINE$ and $SUPPORT_WIN$.</summary>
    public static (Workspace Workspace, FolderEntry Production, FolderEntry Windows, ConnectionEntry Server) Build()
    {
        var production = new FolderEntry { Name = "Production", PlatformId = "psm-paris" };
        var windows = new FolderEntry { Name = "Windows", ParentId = production.Id };
        var server = new ConnectionEntry { Name = "SRV-AD01", ParentId = windows.Id, Account = "$SUPPORT_WIN$", TargetAddress = "srv-ad01.$DOMAINE$" };

        var data = new DataFile
        {
            Entries = { production, windows, server },
            Variables = { new UserVariable { Name = "DOMAINE", Value = "corp.local" }, new UserVariable { Name = "SUPPORT_WIN", Value = "sup_win_admin" } },
        };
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
    public void Variables_AreSortedAndUserIsBuiltIn()
    {
        var (workspace, _, _, _) = Sample.Build();
        workspace.Data.Variables.Add(new UserVariable { Name = "USER", Value = "ignorée" });

        Assert.Equal(new[] { "DOMAINE", "SUPPORT_WIN", "USER" }, workspace.Variables.Select(v => v.Name));
        Assert.Equal("jdupont", workspace.Variables.Single(v => v.Name == "USER").Value);
        Assert.Equal("$SUPPORT_WIN$", workspace.Variables[1].Token);
    }

    [Fact]
    public void FolderVariables_LikeRdm()
    {
        var (workspace, production, windows, server) = Sample.Build();
        production.FolderType = FolderType.Domain;
        production.Name = "corp.local";
        production.CustomFields[0].Value = "sup_domaine";
        windows.CustomFields[1].Value = "srv";

        Assert.Equal("corp.local", workspace.Expand("$DOMAIN_NAME$", server.ParentId, out _));
        Assert.Equal("Windows", workspace.Expand("$PARENT_NAME$", server.ParentId, out _));
        Assert.Equal("Windows", workspace.Expand("$FOLDER_NAME$", server.ParentId, out _));
        Assert.Equal("sup_domaine", workspace.Expand("$custom_field1$", server.ParentId, out _));
        Assert.Equal("sup_domaine", workspace.Expand("$DOMAIN_CUSTOM_FIELD1$", server.ParentId, out _));
        Assert.Equal("srv-01", workspace.Expand("$CUSTOM_FIELD2$-01", server.ParentId, out _));

        workspace.Expand("$SITE_NAME$ $DOMAIN_CUSTOM_FIELD2$", server.ParentId, out var missing);
        Assert.Equal(new[] { "SITE_NAME", "DOMAIN_CUSTOM_FIELD2" }, missing);

        server.Account = "$CUSTOM_FIELD1$";
        server.TargetAddress = "srv-ad01.$DOMAIN_NAME$";
        var resolved = workspace.Resolve(server);
        Assert.Equal("sup_domaine", resolved.Account);
        Assert.Equal("srv-ad01.corp.local", resolved.TargetAddress);
    }

    [Fact]
    public void RdpOptions_InheritFromClosestFolder_UnlessEntrySetsThem()
    {
        var (workspace, production, windows, server) = Sample.Build();
        Assert.True(workspace.Resolve(server).Options.RedirectDrives); // application defaults

        production.DefaultRdpOptions = new RdpOptions { RedirectDrives = false };
        var (options, from) = workspace.InheritedOptions(server.ParentId);
        Assert.Same(production, from);
        Assert.False(workspace.Resolve(server).Options.RedirectDrives);

        windows.DefaultRdpOptions = new RdpOptions { StartFullScreen = true };
        Assert.True(workspace.Resolve(server).Options.StartFullScreen);
        Assert.True(workspace.Resolve(server).Options.RedirectDrives);

        server.Options = new RdpOptions { RedirectClipboard = false };
        Assert.False(workspace.Resolve(server).Options.RedirectClipboard);
        Assert.False(workspace.Resolve(server).Options.StartFullScreen);
    }

    [Fact]
    public void TemplateWithoutOptions_GivesInheritingEntry()
    {
        Assert.Null(new EntryTemplate().CreateEntry("x", "x", null, null).Options);
    }

    [Fact]
    public void Catalog_ListsEveryVariableByCategory_WithValues()
    {
        var (workspace, production, _, server) = Sample.Build();
        production.FolderType = FolderType.Domain;

        var catalog = workspace.Catalog(server.ParentId);
        Assert.Equal("sup_win_admin", catalog.Single(v => v.Name == "SUPPORT_WIN").Value);
        Assert.Equal("Production", catalog.Single(v => v.Name == "DOMAIN_NAME").Value);
        Assert.Null(catalog.Single(v => v.Name == "SITE_NAME").Value);
        Assert.Equal("Windows", catalog.Single(v => v.Name == "PARENT_NAME").Value);
        Assert.All(catalog.Where(v => v.Category != "Mes variables (Paramètres)"), v => Assert.True(Workspace.IsBuiltInName(v.Name), v.Name));
        Assert.Equal(2 + 2 + 1 + 5 + 6 * 6, catalog.Count);
    }

    [Fact]
    public void BuiltInNames_AreReserved()
    {
        Assert.True(Workspace.IsBuiltInName("domain_name"));
        Assert.True(Workspace.IsBuiltInName("CUSTOM_FIELD5"));
        Assert.True(Workspace.IsBuiltInName("SITE_CUSTOM_FIELD3"));
        Assert.False(Workspace.IsBuiltInName("CUSTOM_FIELD6"));
        Assert.False(Workspace.IsBuiltInName("SUPPORT_WIN"));
    }

    [Fact]
    public void Folder_AlwaysHasFiveCustomFields()
    {
        var folder = new FolderEntry { CustomFields = new() { new CustomField { Value = "a" } } };
        Assert.Equal(5, folder.CustomFields.Count);
        Assert.Equal("a", folder.CustomFields[0].Value);
    }

    [Fact]
    public void FolderVariablesFromOlderFiles_MoveToUserVariables()
    {
        var folder = new FolderEntry { Name = "Windows", LegacyVariables = new() { ["SUPPORT_WIN"] = "sup_dossier", ["SUPPORT_SQL"] = "sup_sql" } };
        var data = new DataFile { Entries = { folder }, Variables = { new UserVariable { Name = "support_win", Value = "sup_param" } } };

        data.MigrateFolderVariables();

        Assert.Null(folder.LegacyVariables);
        Assert.Equal("sup_param", data.Variables.Single(v => v.Name.Equals("SUPPORT_WIN", StringComparison.OrdinalIgnoreCase)).Value);
        Assert.Equal("sup_sql", data.Variables.Single(v => v.Name == "SUPPORT_SQL").Value);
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
        Assert.True(entry.Options!.StartFullScreen);
    }
}

public class RdpSessionSettingsTests
{
    [Fact]
    public void ForPsm_UsesPlatformHostAndComponent()
    {
        var (workspace, _, _, server) = Sample.Build();
        server.Protocol = ConnectionProtocol.VSphere;
        var settings = RdpSessionSettings.ForPsm(workspace.Resolve(server), new PsmCredential("jdupont", "secret"));

        Assert.Equal("psm-paris.corp.local", settings.Server);
        Assert.Equal("psm /u sup_win_admin /a srv-ad01.corp.local /c PSM-VSPHERE", settings.StartProgram);
        Assert.DoesNotContain("secret", settings.ToString());
        Assert.False(settings.UseNla);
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
            windows.FolderType = FolderType.Domain;
            windows.CustomFields[2] = new CustomField { Title = "Compte", Value = "sup_x" };
            var store = new EntryStore(path);
            store.Save(workspace.Data);
            store.Save(store.Load()); // second save exercises File.Replace

            var loaded = store.Load();
            var folder = Assert.IsType<FolderEntry>(loaded.Entries[1]);
            Assert.Null(folder.LegacyVariables);
            var loadedWindows = Assert.IsType<FolderEntry>(loaded.Entries[1]);
            Assert.Equal(FolderType.Domain, loadedWindows.FolderType);
            Assert.Equal("sup_x", loadedWindows.CustomFields[2].Value);
            Assert.Equal(5, loadedWindows.CustomFields.Count);
            Assert.IsType<ConnectionEntry>(loaded.Entries[2]);
            Assert.Equal(windows.Id, loaded.Entries[2].ParentId);
            Assert.Equal("Modèle", loaded.Templates.Single().Name);
            Assert.Equal("sup_sql", loaded.Variables.Single(v => v.Name == "SUPPORT_SQL").Value);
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

public class HistoryTests
{
    [Fact]
    public void LatestHistoryKeepsOnlyTheMostRecentConnectionOfEachEntry()
    {
        var data = new DataFile();
        var a = new ConnectionEntry { Name = "SRV-A" };
        var b = new ConnectionEntry { Name = "SRV-B" };
        var start = DateTimeOffset.Now;
        data.AddHistory(a, "x", start);
        data.AddHistory(b, "x", start.AddMinutes(1));
        var latestA = data.AddHistory(a, "x", start.AddMinutes(2));

        var latest = data.LatestHistory().ToList();

        Assert.Equal(2, latest.Count);
        Assert.Same(latestA, latest[0]);
        Assert.Equal(b.Id, latest[1].EntryId);
        Assert.Equal(3, data.History.Count);
    }
}

public class KeePassCommandLineTests
{
    [Theory]
    [InlineData("\"C:\\Tools\\KeePass\\KeePass.exe\" \"%1\"", "C:\\Tools\\KeePass\\KeePass.exe")]
    [InlineData("C:\\Portable\\KeePass.exe %1", "C:\\Portable\\KeePass.exe")]
    [InlineData("nothing", null)]
    public void ExeOf_ReadsTheProgramOfACommandLine(string line, string? expected) =>
        Assert.Equal(expected, Adm.Core.KeePass.KeePassLocator.ExeOf(line));
}

public class VSphereTests
{
    /// <summary>Root (Paris) > corp.example (Domain, support account) > vCenters (vSphere, Compte vSphere) > vc01.</summary>
    private static (Workspace Workspace, FolderEntry Domain, FolderEntry VCenters, ConnectionEntry Vc01) Build()
    {
        var domain = new FolderEntry { Name = "corp.example", FolderType = FolderType.Domain, PlatformId = "psm-paris", SupportAccount = "SUPADM001", SshAccount = "lin_ops#012345_P" };
        var vcenters = new FolderEntry { Name = "vCenters", ParentId = domain.Id, FolderType = FolderType.VSphere, VSphereAccount = "svc_vc@vsphere.example" };
        var vc01 = new ConnectionEntry { Name = "vc01", ParentId = vcenters.Id, Protocol = ConnectionProtocol.VSphere, TargetAddress = "vc01.corp.example" };
        var data = new DataFile { Entries = { domain, vcenters, vc01 } };
        return (new Workspace(data, new ItConfig { Platforms = { Sample.Paris } }, "jdupont"), domain, vcenters, vc01);
    }

    [Fact]
    public void Component_IsFixed_AndMapsBack()
    {
        var entry = new ConnectionEntry { Protocol = ConnectionProtocol.VSphere };
        Assert.Equal("PSM-VSPHERE", entry.ConnectionComponent);
        Assert.Equal(ConnectionProtocol.VSphere, ConnectionComponents.ProtocolOf("psm-vsphere"));
        Assert.DoesNotContain(ConnectionComponents.VSphere, ConnectionComponents.All);
        Assert.True(ConnectionComponents.IsSupported("PSM-VSPHERE"));
    }

    [Fact]
    public void EmptyAccount_InheritsVSphereFolder_AndBuildsPsmCommand()
    {
        var (workspace, _, vcenters, vc01) = Build();
        var resolved = workspace.Resolve(vc01);

        Assert.True(resolved.IsValid, string.Join("; ", resolved.Problems));
        Assert.Equal("svc_vc@vsphere.example", resolved.Account);
        Assert.Same(vcenters, resolved.AccountFrom);
        Assert.False(resolved.UsesPsmp);
        Assert.Equal("psm /u svc_vc@vsphere.example /a vc01.corp.example /c PSM-VSPHERE",
            PsmCommandBuilder.BuildStartProgram(resolved.Account, resolved.TargetAddress, vc01.ConnectionComponent));
    }

    [Fact]
    public void NeverTakesTheWindowsSupportAccount()
    {
        var (workspace, domain, vcenters, vc01) = Build();
        vcenters.VSphereAccount = string.Empty;
        Assert.Contains(Localization.Loc.T("Problem_EmptyVSphereAccount"), workspace.Resolve(vc01).Problems);

        // Directly under the Domain folder: still nothing inherited.
        vc01.ParentId = domain.Id;
        Assert.Null(workspace.InheritedAccount(vc01.ParentId, ConnectionProtocol.VSphere).From);

        // The entry's own account wins.
        vc01.Account = "admin@vsphere.example";
        Assert.Equal("admin@vsphere.example", workspace.Resolve(vc01).Account);
    }

    [Fact]
    public void PsmEntryUnderVSphereFolder_SkipsIt_ForTheSupportAccount()
    {
        var (workspace, domain, vcenters, _) = Build();
        var (account, from) = workspace.InheritedAccount(vcenters.Id, ConnectionProtocol.Rdp);
        Assert.Equal("SUPADM001", account);
        Assert.Same(domain, from);
        Assert.Equal(EntryIcons.VSphereFolder, EntryIcons.Kind(vcenters));
    }

    [Fact]
    public void Json_RoundTrip_KeepsTypeAndAccount()
    {
        var (workspace, _, _, _) = Build();
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"adm-vsphere-{Guid.NewGuid():N}.json");
        DataFile back;
        try
        {
            var store = new EntryStore(path);
            store.Save(workspace.Data);
            Assert.Contains("\"vSphere\"", System.IO.File.ReadAllText(path));
            back = store.Load();
        }
        finally
        {
            System.IO.File.Delete(path);
        }

        var folder = back.Entries.OfType<FolderEntry>().Single(f => f.Name == "vCenters");
        Assert.Equal(FolderType.VSphere, folder.FolderType);
        Assert.Equal("svc_vc@vsphere.example", folder.VSphereAccount);
        Assert.Equal(ConnectionProtocol.VSphere, back.Entries.OfType<ConnectionEntry>().Single().Protocol);
    }
}
