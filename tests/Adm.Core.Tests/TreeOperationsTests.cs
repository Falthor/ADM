using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.Core.Tests;

public class TreeOperationsTests
{
    [Fact]
    public void CopyContents_CopiesTheWholeSubtreeWithNewIds()
    {
        var (workspace, production, windows, server) = Sample.Build();
        var copyId = Guid.NewGuid();
        var copies = workspace.CopyContents(production.Id, copyId);

        Assert.Equal(2, copies.Count);
        var windowsCopy = Assert.IsType<FolderEntry>(copies[0]);
        Assert.NotEqual(windows.Id, windowsCopy.Id);
        Assert.Equal(copyId, windowsCopy.ParentId);
        var serverCopy = Assert.IsType<ConnectionEntry>(copies[1]);
        Assert.NotEqual(server.Id, serverCopy.Id);
        Assert.Equal(windowsCopy.Id, serverCopy.ParentId);
        Assert.Equal(3, workspace.Data.Entries.Count); // nothing added
    }

    [Fact]
    public void Paste_FolderIntoItself_CopiesItOnce()
    {
        var (workspace, production, _, _) = Sample.Build();
        var copy = workspace.Paste(production, production.Id);

        Assert.Equal(production.Id, copy.ParentId);
        Assert.Equal(3 + 3, workspace.Data.Entries.Count);
        Assert.Single(workspace.Children(copy.Id));
    }

    [Fact]
    public void Paste_InSameFolder_RenamesTheCopy()
    {
        var (workspace, _, windows, server) = Sample.Build();
        server.IsFavorite = true;
        var copy = workspace.Paste(server, windows.Id);

        Assert.EndsWith(" - Copie", copy.Name);
        Assert.False(copy.IsFavorite);
    }

    [Fact]
    public void Move_RefusesAFolderInsideItself()
    {
        var (workspace, production, windows, server) = Sample.Build();
        Assert.False(workspace.Move(production, windows.Id));
        Assert.Null(production.ParentId);
        Assert.True(workspace.Move(server, null));
        Assert.Null(server.ParentId);
    }

    [Fact]
    public void Icons_FollowTheType_AndOnlyTheColorIsChosen()
    {
        var (_, production, _, server) = Sample.Build();
        Assert.Equal(EntryIcons.Folder, EntryIcons.Kind(production));
        production.FolderType = FolderType.Domain;
        Assert.Equal(EntryIcons.Domain, EntryIcons.Kind(production));
        Assert.Equal(EntryIcons.Psm, EntryIcons.Kind(server));
        Assert.Equal(EntryIcons.Rdp, EntryIcons.Kind(new RdpEntry()));
        Assert.Equal(EntryIcons.DefaultColor(EntryIcons.Psm), EntryIcons.EffectiveColor(server));
        server.IconColor = "#D13438";
        Assert.Equal("#D13438", EntryIcons.EffectiveColor(server));
        Assert.Equal(11, EntryIcons.Colors.Count);
    }

    [Fact]
    public void Store_KeepsFolderFavoritesAndColors_AndDropsOldIcons()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var (workspace, production, _, server) = Sample.Build();
            production.IsFavorite = true;
            server.IconColor = "#6BB700";
            var store = new EntryStore(path);
            store.Save(workspace.Data);
            Assert.DoesNotContain("\"icon\"", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);

            var loaded = store.Load();
            Assert.True(loaded.Entries.Single(e => e.Id == production.Id).IsFavorite);
            Assert.Equal("#6BB700", Assert.IsType<ConnectionEntry>(loaded.Entries.Single(e => e.Id == server.Id)).IconColor);
        }
        finally
        {
            foreach (var f in new[] { path, path + ".bak" }) File.Delete(f);
        }
    }
}
