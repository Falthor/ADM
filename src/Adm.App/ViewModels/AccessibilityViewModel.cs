using System.Globalization;
using Adm.App.Infrastructure;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.ViewModels;

/// <summary>
/// Paramètres &gt; Accessibilité: overall size, row height, font, and the text size of each part
/// of ADM. Every change is shown at once (Cancel puts the saved sizes back).
/// </summary>
public sealed class AccessibilityViewModel : ObservableObject
{
    private readonly AccessibilitySettings _settings;

    public AccessibilityViewModel(AccessibilitySettings settings)
    {
        _settings = settings;
        Zones = AccessibilityZones.All.Select(z => new ZoneRow(this, z)).ToList();
        Scales = AccessibilitySettings.Scales.Select(s => new Choice<double>(s, $"{s * 100:0} %")).ToList();
        Densities = new[]
        {
            new Choice<string>(Core.Models.Densities.Compact, Loc.T("Access_Compact")),
            new Choice<string>(Core.Models.Densities.Normal, Loc.T("Access_Normal")),
            new Choice<string>(Core.Models.Densities.Comfortable, Loc.T("Access_Comfortable")),
        };
        Fonts = AccessibilitySettings.Fonts.Select(f => new Choice<string>(f, f.Length == 0 ? Loc.T("Access_FontDefault") : f)).ToList();
        ResetCommand = new RelayCommand(_ => Reset(), _ => !_settings.IsDefault);
    }

    public IReadOnlyList<ZoneRow> Zones { get; }

    public IReadOnlyList<Choice<double>> Scales { get; }

    public IReadOnlyList<Choice<string>> Densities { get; }

    public IReadOnlyList<Choice<string>> Fonts { get; }

    public RelayCommand ResetCommand { get; }

    public Choice<double> Scale
    {
        get => Scales.FirstOrDefault(s => Math.Abs(s.Value - _settings.Scale) < 0.001) ?? Scales[1];
        set
        {
            _settings.Scale = value?.Value ?? 1.0;
            Changed();
        }
    }

    public Choice<string> Density
    {
        get => Densities.FirstOrDefault(d => d.Value == _settings.Density) ?? Densities[1];
        set
        {
            _settings.Density = value?.Value ?? Core.Models.Densities.Normal;
            Changed();
        }
    }

    public Choice<string> Font
    {
        get => Fonts.FirstOrDefault(f => string.Equals(f.Value, _settings.Font, StringComparison.OrdinalIgnoreCase)) ?? Fonts[0];
        set
        {
            _settings.Font = value?.Value ?? string.Empty;
            Changed();
        }
    }

    internal AccessibilitySettings Settings => _settings;

    internal void Changed()
    {
        Zoom.Apply(_settings);
        OnPropertyChanged(string.Empty);
        foreach (var zone in Zones)
        {
            zone.Refresh();
        }

        ResetCommand.RaiseCanExecuteChanged();
    }

    private void Reset()
    {
        _settings.Reset();
        Changed();
    }

    /// <summary>One part of ADM: its name, what it covers, its size in a dropdown, and "Par défaut".</summary>
    public sealed class ZoneRow : ObservableObject
    {
        private readonly AccessibilityViewModel _owner;

        public ZoneRow(AccessibilityViewModel owner, string zone)
        {
            _owner = owner;
            Zone = zone;
            Label = Loc.T($"Access_Zone_{zone}");
            Hint = Loc.T($"Access_ZoneHint_{zone}");
            DefaultCommand = new RelayCommand(_ => SelectedSize = Sizes.First(c => c.Value == AccessibilitySettings.DefaultSize), _ => IsChanged);
        }

        /// <summary>9 to 20, the default one marked "13 (par défaut)".</summary>
        public IReadOnlyList<Choice<double>> Sizes => AllSizes;

        private static readonly IReadOnlyList<Choice<double>> AllSizes = AccessibilitySettings.SizeChoices
            .Select(v => new Choice<double>(v, Math.Abs(v - AccessibilitySettings.DefaultSize) < 0.001
                ? Loc.F("Access_SizeDefault", v.ToString("0", CultureInfo.CurrentCulture))
                : v.ToString("0", CultureInfo.CurrentCulture)))
            .ToList();

        public string Zone { get; }

        public string Label { get; }

        public string Hint { get; }

        public Choice<double> SelectedSize
        {
            get => Sizes.FirstOrDefault(c => Math.Abs(c.Value - _owner.Settings.SizeOf(Zone)) < 0.001) ?? Sizes[0];
            set
            {
                if (value is not null && Math.Abs(value.Value - _owner.Settings.SizeOf(Zone)) > 0.001)
                {
                    _owner.Settings.SetSize(Zone, value.Value);
                    _owner.Changed();
                }
            }
        }

        public bool IsChanged => _owner.Settings.IsChanged(Zone);

        public RelayCommand DefaultCommand { get; }

        internal void Refresh()
        {
            OnPropertyChanged(string.Empty);
            DefaultCommand.RaiseCanExecuteChanged();
        }
    }
}

/// <summary>A value and its label, for a dropdown or segmented buttons.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
