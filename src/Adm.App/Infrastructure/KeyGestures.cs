using System.Windows.Input;

namespace Adm.App.Infrastructure;

/// <summary>Converts between gesture strings ("Ctrl+Shift+N") and WPF keys.</summary>
public static class KeyGestures
{
    private static readonly Dictionary<string, Key> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Del"] = Key.Delete,
        ["Suppr"] = Key.Delete,
        ["Ins"] = Key.Insert,
        ["Esc"] = Key.Escape,
        ["Return"] = Key.Enter,
        ["Entrée"] = Key.Enter,
    };

    public static bool TryParse(string? gesture, out Key key, out ModifierKeys modifiers)
    {
        key = Key.None;
        modifiers = ModifierKeys.None;
        var parts = (gesture ?? string.Empty).Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        foreach (var part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModifierKeys.Control; break;
                case "alt": modifiers |= ModifierKeys.Alt; break;
                case "shift" or "maj": modifiers |= ModifierKeys.Shift; break;
                case "win" or "windows": modifiers |= ModifierKeys.Windows; break;
                default: return false;
            }
        }

        var last = parts[^1];
        if (Aliases.TryGetValue(last, out key))
        {
            return true;
        }

        if (last.Length == 1 && char.IsDigit(last[0]))
        {
            last = "D" + last;
        }

        return Enum.TryParse(last, ignoreCase: true, out key) && key != Key.None;
    }

    /// <summary>Gesture as shown in menus, with French key names when the interface is in French (Ctrl+Maj+N, Inser, Suppr).</summary>
    public static string Display(string gesture)
    {
        if (string.IsNullOrEmpty(gesture) || Adm.Core.Localization.Loc.Culture.TwoLetterISOLanguageName != "fr")
        {
            return gesture ?? string.Empty;
        }

        return string.Join("+", gesture.Split('+').Select(p => p switch
        {
            "Shift" => "Maj",
            "Insert" => "Inser",
            "Delete" => "Suppr",
            "Enter" or "Return" => "Entrée",
            "Escape" => "Échap",
            "Tab" => "Tab",
            "Right" => "Droite",
            "Left" => "Gauche",
            _ => p,
        }));
    }

    public static string FormatModifiers(ModifierKeys modifiers) => string.Join("+", ModifierNames(modifiers));

    private static List<string> ModifierNames(ModifierKeys modifiers)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        return parts;
    }

    public static string Format(Key key, ModifierKeys modifiers)
    {
        var parts = ModifierNames(modifiers);
        var name = key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();
        parts.Add(name);
        return string.Join("+", parts);
    }

    /// <summary>Keys that may be used without Ctrl, Alt or Shift.</summary>
    public static bool AllowedAlone(Key key) =>
        key is >= Key.F1 and <= Key.F12 or Key.Enter or Key.Delete or Key.Insert or Key.Escape;

    public static bool IsModifier(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;
}
