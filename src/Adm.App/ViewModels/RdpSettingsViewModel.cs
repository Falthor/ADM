using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.ViewModels;

/// <summary>
/// RDP settings of a folder, an entry or a template: either inherited (shown greyed) or its own.
/// </summary>
public sealed class RdpSettingsViewModel : ObservableObject
{
    private readonly Func<(RdpOptions Options, string Source)> _inherited;
    private readonly Action<RdpOptions?> _apply;
    private RdpOptions _options;
    private bool _inherit;

    /// <param name="own">Current own settings; null = inherited.</param>
    /// <param name="inherited">Settings and source name ("Production", "valeurs par défaut d'ADM"…) given by the parents.</param>
    /// <param name="apply">Stores the result: null when inherited.</param>
    public RdpSettingsViewModel(RdpOptions? own, Func<(RdpOptions Options, string Source)> inherited, Action<RdpOptions?> apply)
    {
        _inherited = inherited;
        _apply = apply;
        _inherit = own is null;
        _options = own ?? inherited().Options.Clone();
    }

    public bool Inherit
    {
        get => _inherit;
        set
        {
            if (!Set(ref _inherit, value))
            {
                return;
            }

            // Start from the inherited values either way, as RDM does.
            Options = _inherited().Options.Clone();
            _apply(value ? null : Options);
            OnPropertyChanged(nameof(IsEditable));
        }
    }

    public bool IsEditable => !_inherit;

    public string InheritLabel => Loc.F("Rdp_Inherit", _inherited().Source);

    /// <summary>Values shown: the inherited ones (read-only) or the entry's own.</summary>
    public RdpOptions Options
    {
        get => _options;
        private set => Set(ref _options, value);
    }

    /// <summary>Call when the parent folder changes.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(InheritLabel));
        if (_inherit)
        {
            Options = _inherited().Options.Clone();
        }
    }
}
