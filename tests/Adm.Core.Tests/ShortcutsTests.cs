using Adm.Core.Models;

namespace Adm.Core.Tests;

public class ShortcutsTests
{
    [Fact]
    public void Every_action_has_a_default()
    {
        foreach (var action in Enum.GetValues<ShortcutAction>())
        {
            Assert.True(Shortcuts.Defaults.ContainsKey(action), action.ToString());
        }

        Assert.Empty(Shortcuts.Conflicts(Shortcuts.Defaults));
    }

    [Fact]
    public void User_gesture_overrides_default_and_default_is_not_stored()
    {
        var settings = new UserSettings();
        Assert.Equal("Ctrl+N", Shortcuts.Effective(settings, ShortcutAction.NewEntry));

        Shortcuts.Set(settings, ShortcutAction.NewEntry, "shift+ctrl+e");
        Assert.Equal("Ctrl+Shift+e", Shortcuts.Effective(settings, ShortcutAction.NewEntry));

        Shortcuts.Set(settings, ShortcutAction.NewEntry, "ctrl+n");
        Assert.Empty(settings.Shortcuts);
        Assert.Equal("Ctrl+N", Shortcuts.Effective(settings, ShortcutAction.NewEntry));
    }

    [Fact]
    public void Disabled_shortcut_is_kept_empty()
    {
        var settings = new UserSettings();
        Shortcuts.Set(settings, ShortcutAction.Delete, string.Empty);
        Assert.Equal(string.Empty, Shortcuts.Effective(settings, ShortcutAction.Delete));
        Assert.Equal(string.Empty, Shortcuts.Effective(settings.Clone(), ShortcutAction.Delete));
    }

    [Fact]
    public void Conflicts_ignore_modifier_order_and_case()
    {
        var gestures = new Dictionary<ShortcutAction, string>
        {
            [ShortcutAction.NewEntry] = "Ctrl+Shift+N",
            [ShortcutAction.NewFolder] = "shift+control+n",
            [ShortcutAction.Edit] = string.Empty,
            [ShortcutAction.Delete] = string.Empty,
        };
        var conflict = Assert.Single(Shortcuts.Conflicts(gestures));
        Assert.Equal(new[] { ShortcutAction.NewEntry, ShortcutAction.NewFolder }, conflict.Actions);
    }
}
