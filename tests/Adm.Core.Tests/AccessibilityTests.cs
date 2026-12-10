using Adm.Core.Models;
using Adm.Core.Storage;
using Xunit;

namespace Adm.Core.Tests;

public class AccessibilityTests
{
    [Fact]
    public void Sizes_AreWhole_Clamped_AndDefaultIsNotSaved()
    {
        var settings = new AccessibilitySettings();
        settings.SetSize(AccessibilityZones.Forms, 11.4);
        Assert.Equal(11, settings.SizeOf(AccessibilityZones.Forms));
        settings.SetSize(AccessibilityZones.Tree, 40);
        Assert.Equal(AccessibilitySettings.MaxSize, settings.SizeOf(AccessibilityZones.Tree));
        settings.SetSize(AccessibilityZones.Tree, AccessibilitySettings.DefaultSize);
        Assert.False(settings.Sizes.ContainsKey(AccessibilityZones.Tree));
        Assert.Equal(12, AccessibilitySettings.SizeChoices.Count);
    }

    [Fact]
    public void Factor_IsSizeTimesOverallSize()
    {
        var settings = new AccessibilitySettings { Scale = 1.5 };
        settings.SetSize(AccessibilityZones.Menus, 26 / 2.0);
        Assert.Equal(1.5 * AccessibilitySettings.BaseScale, settings.FactorOf(AccessibilityZones.Menus), 3);
        Assert.Equal(1.5 * AccessibilitySettings.BaseScale, settings.FactorOf(string.Empty), 3);
        settings.Reset();
        Assert.True(settings.IsDefault);
    }

    [Fact]
    public void Settings_RoundTrip_AndClone()
    {
        var path = Path.Combine(Path.GetTempPath(), "adm-access-" + Guid.NewGuid().ToString("N"), "settings.json");
        var store = new SettingsStore(path);
        var settings = new UserSettings();
        settings.Accessibility.SetSize(AccessibilityZones.Forms, 11);
        settings.Accessibility.Density = Densities.Compact;
        store.Save(settings);

        var back = store.Load();
        Assert.Equal(11, back.Accessibility.SizeOf(AccessibilityZones.Forms));
        Assert.Equal(Densities.Compact, back.Accessibility.Density);
        var clone = back.Clone();
        clone.Accessibility.SetSize(AccessibilityZones.Forms, 15);
        Assert.Equal(11, back.Accessibility.SizeOf(AccessibilityZones.Forms));
    }
}
