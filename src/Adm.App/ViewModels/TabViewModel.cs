namespace Adm.App.ViewModels;

/// <summary>A tab of the main window: the home page or a PSM session.</summary>
public abstract class TabViewModel : ObservableObject
{
    private bool _isSelected;

    public abstract string Title { get; }

    /// <summary>Segoe MDL2 glyph shown before the title.</summary>
    public abstract string Glyph { get; }

    /// <summary>Color of the glyph (already adapted to the theme).</summary>
    public abstract string GlyphColor { get; }

    /// <summary>Color of the thin bar above the tab (folder color); null = none.</summary>
    public virtual string? StripeColor => null;

    /// <summary>Small status dot: null = none.</summary>
    public virtual string? StatusColor => null;

    public virtual string? ToolTip => null;

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
