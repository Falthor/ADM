using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>One choice of the Text color / Tab color lists.</summary>
public sealed record ColorModeChoice(ColorMode Mode, string Label);

/// <summary>
/// Appearance › Left panel › Text color and Tab › Tab color of an entry or folder (edited copy),
/// with the same pastilles as the icon color: Automatique (pastilles greyed, none picked),
/// Custom (a pastille can be picked) or Inherited (the folder's pastille shown, all greyed;
/// "Non défini" when no folder above sets one).
/// </summary>
public sealed class EntryColorsViewModel : ObservableObject
{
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
            OnPropertyChanged();
            RaiseText();
        }
    }

    /// <summary>Pastille shown: own color (Custom), the folder's (Inherited) or none.</summary>
    public string TextColor
    {
        get => Shown(_entry.TextColorMode, _entry.TextColor, f => _workspace.EffectiveTextColor(f));
        set
        {
            if (_entry.TextColorMode == ColorMode.Custom)
            {
                _entry.TextColor = value ?? string.Empty;
                OnPropertyChanged();
            }
        }
    }

    public bool IsTextCustom => TextMode == ColorMode.Custom;

    public bool IsTextUndefined => Undefined(_entry.TextColorMode, f => _workspace.EffectiveTextColor(f));

    public ColorMode TabMode
    {
        get => _entry.TabColorMode;
        set
        {
            _entry.TabColorMode = value;
            OnPropertyChanged();
            RaiseTab();
        }
    }

    public string TabColor
    {
        get => Shown(_entry.TabColorMode, _entry.TabColor, f => _workspace.EffectiveTabColor(f));
        set
        {
            if (_entry.TabColorMode == ColorMode.Custom)
            {
                _entry.TabColor = value ?? string.Empty;
                OnPropertyChanged();
            }
        }
    }

    public bool IsTabCustom => TabMode == ColorMode.Custom;

    public bool IsTabUndefined => Undefined(_entry.TabColorMode, f => _workspace.EffectiveTabColor(f));

    /// <summary>The folder changed in the dialog: what "Inherited" shows follows.</summary>
    public void Refresh()
    {
        RaiseText();
        RaiseTab();
    }

    private void RaiseText()
    {
        OnPropertyChanged(nameof(TextColor));
        OnPropertyChanged(nameof(IsTextCustom));
        OnPropertyChanged(nameof(IsTextUndefined));
    }

    private void RaiseTab()
    {
        OnPropertyChanged(nameof(TabColor));
        OnPropertyChanged(nameof(IsTabCustom));
        OnPropertyChanged(nameof(IsTabUndefined));
    }

    private string Shown(ColorMode mode, string own, Func<FolderEntry, string?> effective) => mode switch
    {
        ColorMode.Custom => own,
        ColorMode.Inherited => Parent is { } folder ? effective(folder) ?? string.Empty : string.Empty,
        _ => string.Empty,
    };

    private bool Undefined(ColorMode mode, Func<FolderEntry, string?> effective) =>
        mode == ColorMode.Inherited && (Parent is not { } folder || effective(folder) is null);

    private FolderEntry? Parent => _workspace.Find(_entry.ParentId) as FolderEntry;
}
