using System.IO.Compression;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.Core.Tests;

[CollectionDefinition("AdmLog", DisableParallelization = true)]
public sealed class AdmLogCollection
{
}

/// <summary>ADM's journal: daily file, levels, IDs instead of names, retention, support export.</summary>
[Collection("AdmLog")]
public sealed class LoggingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "adm-logs-" + Guid.NewGuid().ToString("N"));
    private readonly string _previousFolder = AdmLog.Folder;
    private readonly bool _previousBackground = AdmLog.Background;
    private readonly AdmLogLevel _previousLevel = AdmLog.MinLevel;

    public LoggingTests()
    {
        AdmLog.Flush();
        AdmLog.Folder = _folder;
        AdmLog.Background = false;
        AdmLog.MinLevel = AdmLogLevel.Info;
    }

    public void Dispose()
    {
        AdmLog.Folder = _previousFolder;
        AdmLog.Background = _previousBackground;
        AdmLog.MinLevel = _previousLevel;
        AdmLog.BaseId = null;
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Line_CarriesIdsAndDetail_AndIsReadBack()
    {
        var baseId = Guid.NewGuid();
        var entry = Guid.NewGuid();
        var session = Guid.NewGuid();
        Exception error;
        try
        {
            throw new InvalidOperationException("boom");
        }
        catch (InvalidOperationException ex)
        {
            error = ex;
        }

        var text = AdmLog.Format(new DateTime(2026, 12, 11, 22, 4, 17, 123), AdmLogLevel.Warn, LogCategory.Connection,
            "Connexion en échec :\nligne 2", baseId, entry, session, error);
        Assert.StartsWith($"2026-12-11 22:04:17.123 WARN  [Connexion] base={baseId:D} entry={entry:D} session={session:D} Connexion en échec : ligne 2", text);

        var record = Assert.Single(LogReader.Parse(text.Split(Environment.NewLine)));
        Assert.Equal(AdmLogLevel.Warn, record.Level);
        Assert.Equal("Connexion", record.Category);
        Assert.Equal(baseId, record.BaseId);
        Assert.Equal(entry, record.EntryId);
        Assert.Equal(session, record.SessionId);
        Assert.Equal("Connexion en échec : ligne 2", record.Message);
        Assert.Contains("InvalidOperationException: boom", record.Detail);
        Assert.True(record.Matches(entry.ToString("D")[..8]));
    }

    [Fact]
    public void Write_GoesToTheFileOfTheDay_AndDebugOnlyWhenOn()
    {
        var marker = Guid.NewGuid().ToString("N");
        AdmLog.Info(LogCategory.App, "info " + marker);
        AdmLog.Debug(LogCategory.App, "debug " + marker);
        AdmLog.MinLevel = AdmLogLevel.Debug;
        AdmLog.Debug(LogCategory.App, "debug2 " + marker);

        var lines = LogReader.ReadDay(DateTime.Today).Where(r => r.Message.Contains(marker)).ToList();
        Assert.Equal(new[] { "info " + marker, "debug2 " + marker }, lines.Select(l => l.Message));
        Assert.True(File.Exists(AdmLog.FileOf(DateTime.Today)));
        Assert.Contains(DateTime.Today, AdmLog.Days());
    }

    [Fact]
    public void PluginFile_IsMergedIntoTheDay()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(AdmLog.PluginFileOf(DateTime.Today), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} WARN  [KeePass] Appelant refusé : processus 42 (x.exe).{Environment.NewLine}");
        var record = Assert.Single(LogReader.ReadDay(DateTime.Today), r => r.Source == "keepass-bridge");
        Assert.Equal(AdmLogLevel.Warn, record.Level);
        Assert.Equal("KeePass", record.Category);
    }

    [Fact]
    public void Purge_KeepsOnlyTheRetentionDays()
    {
        Directory.CreateDirectory(_folder);
        var old = AdmLog.FileOf(DateTime.Today.AddDays(-20));
        var oldPlugin = AdmLog.PluginFileOf(DateTime.Today.AddDays(-15));
        var recent = AdmLog.FileOf(DateTime.Today.AddDays(-13));
        foreach (var file in new[] { old, oldPlugin, recent })
        {
            File.WriteAllText(file, "x");
        }

        AdmLog.Configure(AdmLogLevel.Info, 14);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(oldPlugin));
        Assert.True(File.Exists(recent));

        AdmLog.Configure(AdmLogLevel.Info, 0);
        Assert.Equal(AdmLog.DefaultRetentionDays, AdmLog.RetentionDays);
    }

    [Fact]
    public void SupportExport_HoldsTheDayAndDiagnostics()
    {
        AdmLog.Warn(LogCategory.Storage, "export test");
        var zip = Path.Combine(_folder, "support.zip");
        LogReader.ExportForSupport(DateTime.Today, zip, "ADM 0.1.0");
        using var archive = ZipFile.OpenRead(zip);
        Assert.Contains(archive.Entries, e => e.Name == Path.GetFileName(AdmLog.FileOf(DateTime.Today)));
        Assert.Contains(archive.Entries, e => e.Name == "diagnostic.txt");
    }

    [Theory]
    [InlineData("", "", AdmLogLevel.Info)]
    [InlineData("", "debug", AdmLogLevel.Debug)]
    [InlineData("info", "DEBUG", AdmLogLevel.Info)]
    [InlineData("debug", "", AdmLogLevel.Debug)]
    [InlineData("", "error", AdmLogLevel.Info)]
    public void Level_UserChoiceThenIt(string user, string it, AdmLogLevel expected)
    {
        var settings = new UserSettings { LogLevel = user };
        Assert.Equal(expected, settings.EffectiveLogLevel(new ItConfig { LogLevel = it }));
    }

    [Fact]
    public void ItConfig_ReadsJournalAndSupportKeys()
    {
        var path = Path.Combine(_folder, "adm-config.json");
        Directory.CreateDirectory(_folder);
        File.WriteAllText(path, """{ "logLevel": "debug", "LogRetentionDays": 30, "supportEmail": "support@corp.example", "platforms": [ { "id": "old", "kind": "onPrem", "psmHost": "psm.corp.example" } ] }""");
        var config = ItConfigStore.Load(path);
        Assert.Equal("debug", config.LogLevel);
        Assert.Equal(30, config.LogRetentionDays);
        Assert.Equal("support@corp.example", config.SupportEmail);
        Assert.Equal(ItConfigState.Read, ItConfigStore.LastState);
        Assert.True(ItConfigStore.LastWasLegacy);

        ItConfigStore.Load(Path.Combine(_folder, "missing.json"));
        Assert.Equal(ItConfigState.Missing, ItConfigStore.LastState);
    }

    [Fact]
    public void Entry_IsFoundByItsId()
    {
        var entry = new ConnectionEntry { Name = "srv" };
        var id = entry.Id.ToString("D");
        Assert.True(entry.HasIdPrefix(id));
        Assert.True(entry.HasIdPrefix(id[..8]));
        Assert.True(entry.HasIdPrefix("entry=" + id[..8]));
        Assert.True(entry.HasIdPrefix(id.ToUpperInvariant()));
        Assert.False(entry.HasIdPrefix(id[..7]));
        Assert.False(entry.HasIdPrefix("srv"));
    }

    [Fact]
    public void Problems_HaveCodesWithoutAccountNorServer()
    {
        var entry = new ConnectionEntry { Name = "srv", Account = "ZZADM001", TargetAddress = string.Empty, PlatformId = "nowhere" };
        var workspace = new Workspace(new DataFile { Entries = { entry } }, new ItConfig(), "user");
        var resolved = workspace.Resolve(entry);
        Assert.Contains("Problem_UnknownPlatform(nowhere)", resolved.ProblemCodes);
        Assert.Contains("Problem_EmptyFqdn", resolved.ProblemCodes);
        Assert.Equal(resolved.Problems.Count, resolved.ProblemCodes.Count);
        Assert.DoesNotContain(resolved.ProblemCodes, c => c.Contains("ZZADM001", StringComparison.Ordinal));
    }

    [Fact]
    public void EntriesFile_GetsAnIdOnce()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "entries.json");
        File.WriteAllText(path, """{ "version": 2, "entries": [] }""");
        var store = new EntryStore(path);
        var first = store.Load().Id;
        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(first, store.Load().Id);
    }
}
