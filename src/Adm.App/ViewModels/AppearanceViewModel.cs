using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>
/// "Apparence" page of the entry and folder windows: icon color, "" = Automatique
/// (the color of the entry's connection method, or of the folder type).
/// </summary>
public sealed class AppearanceViewModel : ObservableObject
{
    private readonly Func<string> _autoColor;
    private readonly Func<string?> _autoKey;
    private readonly Action<string> _apply;
    private string _kind;
    private string _color;

    public AppearanceViewModel(string kind, string color, Func<string> autoColor, Func<string?> autoKey, Action<string> apply, bool isFolder = false)
    {
        Hint = Loc.T(isFolder ? "Appearance_FolderHint" : "Appearance_EntryHint");
        _kind = kind;
        _color = color ?? string.Empty;
        _autoColor = autoColor;
        _autoKey = autoKey;
        _apply = apply;
        ResetCommand = new RelayCommand(_ => Color = string.Empty, _ => !IsAuto);
    }

    public RelayCommand ResetCommand { get; }

    /// <summary>Left panel › Text color and Tab › Tab color.</summary>
    public EntryColorsViewModel? Colors { get; init; }

    /// <summary>Text under the pastilles.</summary>
    public string Hint { get; }

    public string Kind
    {
        get => _kind;
        set
        {
            if (Set(ref _kind, value))
            {
                Refresh();
            }
        }
    }

    /// <summary>Chosen color; "" = Automatique.</summary>
    public string Color
    {
        get => _color;
        set
        {
            if (Set(ref _color, value ?? string.Empty))
            {
                _apply(_color);
                OnPropertyChanged(nameof(IsAuto));
                OnPropertyChanged(nameof(StateText));
                OnPropertyChanged(nameof(Brush));
                ResetCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsAuto => _color.Length == 0;

    /// <summary>Raw "Automatique" color (before theme adaptation).</summary>
    public string AutoColor => _autoColor();

    /// <summary>"Automatique · PSM · PVWA (SSO) → Violet" or "Choisie à la main : Rouge".</summary>
    public string StateText => IsAuto
        ? (_autoKey() is { } key
            ? Loc.F("Appearance_AutoMethod", Loc.T($"AutoColor_{key}"), NameOf(AutoColor))
            : Loc.F("Appearance_AutoType", NameOf(AutoColor)))
        : Loc.F("Appearance_Manual", NameOf(_color));

    /// <summary>Color the icon is drawn with, adapted to the theme.</summary>
    public string Brush => ThemeManager.Adapt(IsAuto ? AutoColor : _color);

    /// <summary>The automatic color may change (platform, folder or type changed).</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(AutoColor));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(Brush));
    }

    private static string NameOf(string color) =>
        EntryIcons.ColorName(color) is { } name ? Loc.T($"Color_{name}") : color;
}
