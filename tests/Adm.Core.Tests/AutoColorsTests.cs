using Adm.Core.Models;
using Xunit;

namespace Adm.Core.Tests;

public class AutoColorsTests
{
    [Fact]
    public void Methods_have_their_builtin_colors()
    {
        Assert.Equal("#C239B3", EntryIcons.MethodColor(AutoColors.Pvwa));
        Assert.Equal("#7A7574", EntryIcons.MethodColor(AutoColors.Rdp));
        Assert.Equal("#2B88D8", EntryIcons.MethodColor(AutoColors.KeePass));
    }

    [Fact]
    public void A_chosen_color_wins_over_the_automatic_one()
    {
        var rdp = new RdpEntry { Name = "PC-01" };
        Assert.Equal(AutoColors.Default(AutoColors.Rdp), EntryIcons.EffectiveColor(rdp));
        rdp.IconColor = "#D13438";
        Assert.Equal("#D13438", EntryIcons.EffectiveColor(rdp));
    }
}
