using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>One choice of the Text color / Tab color lists.</summary>
public sealed record ColorModeChoice(ColorMode Mode, string Label);

/// <summary>
/// Appearance › Left panel › Text color and Tab › Tab color of an entry or folder (edited copy):
/// Automatique (default, color not changeable), Custom (spectrum) or Inherited (folder just above).
/// </summary>
public sealed class EntryColorsViewModel : ObservableObject
{
    private const string DefaultTextColor = "#FF8C00";
    private const string DefaultTabColor = "#E81123";

    private readonly Entry _entry;
    private readonly Workspace _workspace;

    public EntryColorsViewModel(Entry entry, Workspace workspace)
    {
        _entry = entry;
        _workspace = workspace;
    }

    public IReadOnlyList<ColorModeChoice> Modes { get; } = new[]
    {
        new ColorModeChoice(ColorMode.Automatic, Loc.T("EntryColor_Automatic")),
        new ColorModeChoice(ColorMode.Custom, Loc.T("EntryColor_Custom")),
        new ColorModeChoice(ColorMode.Inherited, Loc.T("EntryColor_Inherited")),
    };

    public ColorMode TextMode
    {
        get => _entry.TextColorMode;
        set
        {
            _entry.TextColorMode = value;
            if (value == ColorMode.Custom && !Workspace.IsColor(_entry.TextColor))
            {
                _entry.TextColor = DefaultTextColor;
                OnPropertyChanged(nameof(TextColor));
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTextCustom));
            OnPropertyChanged(nameof(TextHint));
        }
    }

    public string TextColor
    {
        get => _entry.TextColor;
        set { _entry.TextColor = value ?? string.Empty; OnPropertyChanged(); }
    }

    public bool IsTextCustom => TextMode == ColorMode.Custom;

    public string TextHint => TextMode switch
    {
        ColorMode.Automatic => Loc.T("EntryColor_TextAutoHint"),
        ColorMode.Inherited => Inherited(f => _workspace.EffectiveTextColor(f)),
        _ => string.Empty,
    };

    public ColorMode TabMode
    {
        get => _entry.TabColorMode;
        set
        {
            _entry.TabColorMode = value;
            if (value == ColorMode.Custom && !Workspace.IsColor(_entry.TabColor))
            {
                _entry.TabColor = DefaultTabColor;
                OnPropertyChanged(nameof(TabColor));
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(IsTabCustom));
            OnPropertyChanged(nameof(TabHint));
        }
    }

    public string TabColor
    {
        get => _entry.TabColor;
        set { _entry.TabColor = value ?? string.Empty; OnPropertyChanged(); }
    }

    public bool IsTabCustom => TabMode == ColorMode.Custom;

    public string TabHint => TabMode switch
    {
        ColorMode.Automatic => Loc.T("EntryColor_TabAutoHint"),
        ColorMode.Inherited => Inherited(f => _workspace.EffectiveTabColor(f)),
        _ => string.Empty,
    };

    /// <summary>The folder moved in the dialog: the "Inherited" hints follow.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(TextHint));
        OnPropertyChanged(nameof(TabHint));
    }

    /// <summary>"Comme le dossier « Paris » : #E81123" (or Automatique).</summary>
    private string Inherited(Func<FolderEntry, string?> effective) =>
        _workspace.Find(_entry.ParentId) is FolderEntry folder
            ? Loc.F("EntryColor_InheritedFrom", folder.Name, effective(folder) ?? Loc.T("EntryColor_Automatic"))
            : Loc.T("EntryColor_InheritedRoot");
}
