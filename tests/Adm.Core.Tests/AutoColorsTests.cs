using Adm.Core.Models;
using Xunit;

namespace Adm.Core.Tests;

public class AutoColorsTests
{
    [Fact]
    public void Methods_have_their_builtin_colors_until_the_user_changes_them()
    {
        var settings = new UserSettings();
        Assert.Equal("#C239B3", AutoColors.ColorOf(AutoColors.Pvwa, settings));
        Assert.Equal("#7A7574", AutoColors.ColorOf(AutoColors.Rdp, settings));
        Assert.Equal("#2B88D8", AutoColors.ColorOf(AutoColors.KeePass, settings));

        settings.AutoColors[AutoColors.Pvwa] = "#107C41";
        Assert.Equal("#107C41", AutoColors.ColorOf(AutoColors.Pvwa, settings));
        Assert.Equal("#107C41", settings.Clone().AutoColors[AutoColors.Pvwa]);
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
