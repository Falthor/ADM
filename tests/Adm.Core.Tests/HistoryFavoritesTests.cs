using Adm.Core.Models;

namespace Adm.Core.Tests;

public class HistoryFavoritesTests
{
    [Fact]
    public void MoveFavorite_PutsTheCardAtTheTargetPlace()
    {
        var data = new DataFile();
        var a = new ConnectionEntry { Name = "A", IsFavorite = true };
        var b = new ConnectionEntry { Name = "B", IsFavorite = true };
        var c = new ConnectionEntry { Name = "C", IsFavorite = true };
        data.Entries.AddRange(new Entry[] { a, b, c, new ConnectionEntry { Name = "D" } });

        Assert.Equal(new[] { "A", "B", "C" }, data.OrderedFavorites().Select(e => e.Name));
        data.MoveFavorite(c.Id, a.Id);
        Assert.Equal(new[] { "C", "A", "B" }, data.OrderedFavorites().Select(e => e.Name));
    }

    [Fact]
    public void LatestHistory_FiltersByDate_AndRemoveHistoryDropsTheEntry()
    {
        var data = new DataFile();
        var a = new ConnectionEntry { Name = "A" };
        var b = new ConnectionEntry { Name = "B" };
        data.AddHistory(a, "x", DateTimeOffset.Now.AddDays(-10));
        data.AddHistory(b, "x", DateTimeOffset.Now);
        data.AddHistory(a, "x", DateTimeOffset.Now.AddDays(-9));

        Assert.Single(data.LatestHistory(DateTimeOffset.Now.AddDays(-1)));
        Assert.Equal(2, data.LatestHistory(null).Count());
        Assert.Equal(2, data.RemoveHistory(a.Id));
        Assert.Single(data.History);
    }
}
