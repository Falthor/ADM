using Adm.Core.KeePass;

namespace Adm.Core.Tests;

public class KeePassLocatorTests
{
    [Fact]
    public void Describe_MissingFile_IsNull()
    {
        Assert.Null(KeePassLocator.Describe(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "KeePass.exe")));
        Assert.Null(KeePassLocator.Describe(""));
    }

    [Fact]
    public void Describe_FindsPluginBelowKeePassFolder()
    {
        var folder = Directory.CreateTempSubdirectory("adm-kp-").FullName;
        try
        {
            var exe = Path.Combine(folder, "KeePass.exe");
            File.WriteAllText(exe, "");
            Assert.False(KeePassLocator.Describe(exe)!.HasPlugin);

            Directory.CreateDirectory(Path.Combine(folder, "Plugins"));
            File.WriteAllText(Path.Combine(folder, "Plugins", KeePassLocator.PluginFile), "");
            var install = KeePassLocator.Describe(exe)!;
            Assert.True(install.HasPlugin);
            Assert.Equal(exe, install.ExePath);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
