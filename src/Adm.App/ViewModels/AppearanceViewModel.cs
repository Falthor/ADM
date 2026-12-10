using Adm.App.Infrastructure;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>
/// "Apparence" page of the entry and folder windows: icon color, "" = Automatique
/// (the color of the entry's connection method, or of the folder type).
/// </summary>
public sealed class AppearanceViewModel : ObservableObject
{
    private readonly Func<string> _autoColor;
    private readonly Action<string> _apply;
    private string _kind;
    private string _color;

    public AppearanceViewModel(string kind, string color, Func<string> autoColor, Action<string> apply)
    {
        _kind = kind;
        _color = color ?? string.Empty;
        _autoColor = autoColor;
        _apply = apply;
    }

    /// <summary>Left panel › Text color and Tab › Tab color.</summary>
    public EntryColorsViewModel? Colors { get; init; }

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
                OnPropertyChanged(nameof(Brush));
            }
        }
    }

    public bool IsAuto => _color.Length == 0;

    /// <summary>Raw "Automatique" color (before theme adaptation).</summary>
    public string AutoColor => _autoColor();

    /// <summary>Color the icon is drawn with, adapted to the theme.</summary>
    public string Brush => ThemeManager.Adapt(IsAuto ? AutoColor : _color);

    /// <summary>The automatic color may change (platform, folder or type changed).</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(AutoColor));
        OnPropertyChanged(nameof(Brush));
    }

}
