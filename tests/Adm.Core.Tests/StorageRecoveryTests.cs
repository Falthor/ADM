using Adm.Core.Models;
using Adm.Core.Storage;
using Adm.Core.Transfer;
using Xunit;

namespace Adm.Core.Tests;

public class StorageRecoveryTests
{
    [Fact]
    public void DamagedSettings_AreReplacedByThePreviousSave()
    {
        var dir = Directory.CreateTempSubdirectory("adm-recovery").FullName;
        var path = Path.Combine(dir, "settings.json");
        var store = new SettingsStore(path);
        store.Save(new UserSettings { Language = "fr" });
        store.Save(new UserSettings { Language = "en" }); // the "fr" save becomes settings.json.bak
        File.WriteAllText(path, "{ \"language\": \"en\", "); // cut in the middle

        StorageRecovery.Take();
        var loaded = store.Load();

        Assert.Equal("fr", loaded.Language);
        var recovered = Assert.Single(StorageRecovery.Take());
        Assert.Equal(path, recovered.Path);
        Assert.True(File.Exists(recovered.DamagedCopy));
        Assert.Equal("fr", store.Load().Language); // the restored file now reads normally
    }

    [Fact]
    public void DamagedFileWithoutBackup_StillFails()
    {
        var dir = Directory.CreateTempSubdirectory("adm-recovery").FullName;
        var path = Path.Combine(dir, "settings.json");
        File.WriteAllText(path, "not json");

        Assert.ThrowsAny<System.Text.Json.JsonException>(() => new SettingsStore(path).Load());
    }

    [Fact]
    public void Export_RecordsItsIterations_AndOldExportsStillOpen()
    {
        var (protection, key) = ExportProtection.Create("secret");
        Assert.Equal(ExportProtection.CurrentIterations, protection.Iterations);
        Assert.Equal(key, protection.Open("secret"));

        // Export made before the count was written: 0 means the former 200 000.
        var old = new ExportProtection { Salt = protection.Salt, Check = protection.Check, Iterations = 0 };
        Assert.NotNull(old.Open("secret"));
        Assert.Null(old.Open("wrong"));
    }
}
