using Adm.Core.Localization;

namespace Adm.Core.Models;

/// <summary>Actions that can have a keyboard shortcut.</summary>
public enum ShortcutAction
{
    Connect,
    QuickConnect,
    QuickSearch,
    Home,
    AddEntry,
    NewEntry,
    NewFolder,
    Edit,
    Rename,
    Move,
    Duplicate,
    Delete,
    Properties,
    ExpandAll,
    CollapseAll,
    CopyEntry,
    PasteEntry,
    CopyHost,
    CopyUserName,
    CopyPassword,
    Templates,
    Settings,
    CloseTab,
    NextTab,
    PreviousTab,
    Reconnect,
    EmergencyConnect,
}

/// <summary>
/// Default shortcuts and the user's own (saved per user in the settings). Gestures are
/// strings such as "Ctrl+Shift+N", "F2" or "Delete"; an empty string disables the action.
/// </summary>
public static class Shortcuts
{
    public static IReadOnlyDictionary<ShortcutAction, string> Defaults { get; } = new Dictionary<ShortcutAction, string>
    {
        [ShortcutAction.Connect] = "Enter",
        [ShortcutAction.QuickConnect] = "Ctrl+K",
        [ShortcutAction.QuickSearch] = "Ctrl+F",
        [ShortcutAction.Home] = "Ctrl+H",
        [ShortcutAction.AddEntry] = "Insert",
        [ShortcutAction.NewEntry] = "Ctrl+N",
        [ShortcutAction.NewFolder] = "Ctrl+Shift+N",
        [ShortcutAction.Edit] = "Ctrl+E",
        [ShortcutAction.Rename] = "F2",
        [ShortcutAction.Move] = string.Empty,
        [ShortcutAction.Duplicate] = "Ctrl+D",
        [ShortcutAction.Delete] = "Ctrl+Delete",
        [ShortcutAction.Properties] = string.Empty,
        [ShortcutAction.ExpandAll] = "Ctrl+Shift+Right",
        [ShortcutAction.CollapseAll] = "Ctrl+Shift+Left",
        [ShortcutAction.CopyEntry] = "Ctrl+C",
        [ShortcutAction.PasteEntry] = "Ctrl+V",
        [ShortcutAction.CopyHost] = string.Empty,
        [ShortcutAction.CopyUserName] = "Ctrl+B",
        [ShortcutAction.CopyPassword] = "Ctrl+Shift+B",
        [ShortcutAction.Templates] = "Ctrl+T",
        [ShortcutAction.Settings] = "Ctrl+Alt+S",
        [ShortcutAction.CloseTab] = "Ctrl+W",
        [ShortcutAction.NextTab] = "Ctrl+Tab",
        [ShortcutAction.PreviousTab] = "Ctrl+Shift+Tab",
        [ShortcutAction.Reconnect] = "Ctrl+Shift+R",
        [ShortcutAction.EmergencyConnect] = "Ctrl+Shift+E",
    };

    /// <summary>Label shown in Settings > Shortcuts.</summary>
    public static string Label(ShortcutAction action) => Loc.T(action switch
    {
        ShortcutAction.Connect => "Shortcut_Connect",
        ShortcutAction.QuickConnect => "Shortcut_QuickConnect",
        ShortcutAction.QuickSearch => "Shortcut_QuickSearch",
        ShortcutAction.Home => "Shortcut_Home",
        ShortcutAction.AddEntry => "Shortcut_AddEntry",
        ShortcutAction.NewEntry => "Shortcut_NewEntry",
        ShortcutAction.NewFolder => "Shortcut_NewFolder",
        ShortcutAction.Edit => "Shortcut_Edit",
        ShortcutAction.Rename => "Shortcut_Rename",
        ShortcutAction.Move => "Shortcut_Move",
        ShortcutAction.Duplicate => "Shortcut_Duplicate",
        ShortcutAction.Delete => "Shortcut_Delete",
        ShortcutAction.Properties => "Shortcut_Properties",
        ShortcutAction.ExpandAll => "Shortcut_ExpandAll",
        ShortcutAction.CollapseAll => "Shortcut_CollapseAll",
        ShortcutAction.CopyEntry => "Shortcut_CopyEntry",
        ShortcutAction.PasteEntry => "Shortcut_PasteEntry",
        ShortcutAction.CopyHost => "Shortcut_CopyHost",
        ShortcutAction.CopyUserName => "Shortcut_CopyUserName",
        ShortcutAction.CopyPassword => "Shortcut_CopyPassword",
        ShortcutAction.Templates => "Shortcut_Templates",
        ShortcutAction.Settings => "Shortcut_Settings",
        ShortcutAction.CloseTab => "Shortcut_CloseTab",
        ShortcutAction.NextTab => "Shortcut_NextTab",
        ShortcutAction.Reconnect => "Shortcut_Reconnect",
        ShortcutAction.EmergencyConnect => "Shortcut_Emergency",
        _ => "Shortcut_PreviousTab",
    });

    /// <summary>The user's gesture for <paramref name="action"/>, else the default.</summary>
    public static string Effective(UserSettings settings, ShortcutAction action) =>
        settings.Shortcuts.TryGetValue(action.ToString(), out var gesture) ? gesture : Defaults[action];

    /// <summary>Stores <paramref name="gesture"/>; a gesture equal to the default is not stored, so later default changes apply.</summary>
    public static void Set(UserSettings settings, ShortcutAction action, string gesture)
    {
        gesture = Normalize(gesture);
        if (string.Equals(gesture, Defaults[action], StringComparison.OrdinalIgnoreCase))
        {
            settings.Shortcuts.Remove(action.ToString());
        }
        else
        {
            settings.Shortcuts[action.ToString()] = gesture;
        }
    }

    /// <summary>Gestures used by more than one action, with those actions.</summary>
    public static IReadOnlyList<(string Gesture, IReadOnlyList<ShortcutAction> Actions)> Conflicts(IReadOnlyDictionary<ShortcutAction, string> gestures) =>
        gestures
            .Where(g => g.Value.Length > 0)
            .GroupBy(g => Normalize(g.Value), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => (g.Key, (IReadOnlyList<ShortcutAction>)g.Select(x => x.Key).OrderBy(a => a).ToList()))
            .ToList();

    /// <summary>Canonical form: modifiers in the order Ctrl, Alt, Shift, Win, then the key.</summary>
    public static string Normalize(string gesture)
    {
        var parts = (gesture ?? string.Empty).Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return string.Empty;
        }

        var order = new[] { "Ctrl", "Alt", "Shift", "Win" };
        var modifiers = parts[..^1]
            .Select(p => p.Equals("Control", StringComparison.OrdinalIgnoreCase) ? "Ctrl" : p.Equals("Windows", StringComparison.OrdinalIgnoreCase) ? "Win" : p)
            .Select(p => order.FirstOrDefault(o => o.Equals(p, StringComparison.OrdinalIgnoreCase)) ?? p)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => Array.IndexOf(order, p) is var i && i < 0 ? 99 : i);
        return string.Join("+", modifiers.Append(parts[^1]));
    }
}
