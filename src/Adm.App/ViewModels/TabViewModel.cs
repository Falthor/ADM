namespace Adm.App.ViewModels;

/// <summary>A tab of the main window: the home page or a PSM session.</summary>
public abstract class TabViewModel : ObservableObject
{
    private bool _isSelected;

    /// <summary>Id of the connection shown in the journal (session=…): a new one at each connection or reconnection.</summary>
    public Guid SessionId { get; private set; } = Guid.NewGuid();

    /// <summary>Entry of the tab for the journal (entry=…); null for the home page, tools and emergency accounts.</summary>
    public virtual Guid? LogEntryId => null;

    /// <summary>Starts a new connection id (reconnection).</summary>
    protected void NewSessionId() => SessionId = Guid.NewGuid();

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

    private string? _tabColor;

    /// <summary>Appearance › Tab › Tab color of the entry: the tab and a frame around the session; null = none.</summary>
    public string? TabColor
    {
        get => _tabColor;
        set
        {
            if (Set(ref _tabColor, value))
            {
                OnPropertyChanged(nameof(HasTabColor));
                OnPropertyChanged(nameof(TabTextColor));
            }
        }
    }

    public bool HasTabColor => _tabColor is not null;

    /// <summary>Black or white, whichever reads best on <see cref="TabColor"/>.</summary>
    public string TabTextColor
    {
        get
        {
            if (_tabColor is not { Length: 7 } hex)
            {
                return "#FFFFFF";
            }

            var r = Convert.ToInt32(hex.Substring(1, 2), 16);
            var g = Convert.ToInt32(hex.Substring(3, 2), 16);
            var b = Convert.ToInt32(hex.Substring(5, 2), 16);
            return (0.299 * r) + (0.587 * g) + (0.114 * b) > 150 ? "#000000" : "#FFFFFF";
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }
}
