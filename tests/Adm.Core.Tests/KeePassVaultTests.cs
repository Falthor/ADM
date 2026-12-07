using Adm.Core.KeePass;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Security;
using KeePassLib.Serialization;

namespace Adm.Core.Tests;

public sealed class KeePassVaultTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".kdbx");
    private readonly PwUuid _psmUuid;

    public KeePassVaultTests()
    {
        var key = new CompositeKey();
        key.AddUserKey(new KcpPassword("maitre"));
        var db = new PwDatabase();
        db.New(IOConnectionInfo.FromPath(_path), key);
        db.RootGroup.Name = "Racine";

        var cyberArk = new PwGroup(true, true, "CyberArk", PwIcon.Folder);
        db.RootGroup.AddGroup(cyberArk, true);
        var entry = new PwEntry(true, true);
        entry.Strings.Set(PwDefs.TitleField, new ProtectedString(false, "PSM"));
        entry.Strings.Set(PwDefs.UserNameField, new ProtectedString(false, "jdoe"));
        entry.Strings.Set(PwDefs.PasswordField, new ProtectedString(true, "s3cret"));
        cyberArk.AddEntry(entry, true);
        _psmUuid = entry.Uuid;

        db.Save(null);
        db.Close();
    }

    [Theory]
    [InlineData("CyberArk\\PSM")]
    [InlineData("Racine\\CyberArk\\PSM")]
    [InlineData("cyberark/psm")]
    [InlineData("PSM")]
    public void GetCredential_FindsEntryByPath(string path)
    {
        using var vault = KeePassVault.Open(_path, "maitre");
        var credential = vault.GetCredential(path);
        Assert.Equal("jdoe", credential.UserName);
        Assert.Equal("s3cret", credential.Password);
        Assert.DoesNotContain("s3cret", credential.ToString());
    }

    [Fact]
    public void GetCredential_PrefersUuid()
    {
        using var vault = KeePassVault.Open(_path, "maitre");
        Assert.Equal("jdoe", vault.GetCredential("introuvable", _psmUuid.ToHexString()).UserName);
    }

    [Fact]
    public void Open_WrongPassword_Throws()
    {
        var ex = Assert.Throws<KeePassException>(() => KeePassVault.Open(_path, "faux"));
        Assert.Equal("Mot de passe maître incorrect.", ex.Message);
    }

    [Fact]
    public void GetCredential_UnknownEntry_Throws()
    {
        using var vault = KeePassVault.Open(_path, "maitre");
        Assert.Throws<KeePassException>(() => vault.GetCredential("CyberArk\\Autre"));
        Assert.Equal(new[] { "CyberArk\\PSM" }, vault.ListEntryPaths());
    }

    public void Dispose() => File.Delete(_path);
}
