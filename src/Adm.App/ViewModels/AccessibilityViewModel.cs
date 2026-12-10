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

    /// <summary>One part of ADM: its name, what it covers, its size with "−" / "+" and "Par défaut".</summary>
    public sealed class ZoneRow : ObservableObject
    {
        private readonly AccessibilityViewModel _owner;

        public ZoneRow(AccessibilityViewModel owner, string zone)
        {
            _owner = owner;
            Zone = zone;
            Label = Loc.T($"Access_Zone_{zone}");
            Hint = Loc.T($"Access_ZoneHint_{zone}");
            SmallerCommand = new RelayCommand(_ => Step(-0.5), _ => Size > AccessibilitySettings.MinSize);
            LargerCommand = new RelayCommand(_ => Step(0.5), _ => Size < AccessibilitySettings.MaxSize);
            DefaultCommand = new RelayCommand(_ => SetSize(AccessibilitySettings.DefaultSize), _ => IsChanged);
        }

        public string Zone { get; }

        public string Label { get; }

        public string Hint { get; }

        public double Size => _owner.Settings.SizeOf(Zone);

        public string SizeLabel => Size.ToString("0.#", CultureInfo.CurrentCulture);

        public bool IsChanged => _owner.Settings.IsChanged(Zone);

        public RelayCommand SmallerCommand { get; }

        public RelayCommand LargerCommand { get; }

        public RelayCommand DefaultCommand { get; }

        internal void Refresh()
        {
            OnPropertyChanged(string.Empty);
            SmallerCommand.RaiseCanExecuteChanged();
            LargerCommand.RaiseCanExecuteChanged();
            DefaultCommand.RaiseCanExecuteChanged();
        }

        private void Step(double delta) => SetSize(Size + delta);

        private void SetSize(double size)
        {
            _owner.Settings.SetSize(Zone, size);
            _owner.Changed();
        }
    }
}

/// <summary>A value and its label, for a dropdown or segmented buttons.</summary>
public sealed record Choice<T>(T Value, string Label)
{
    public override string ToString() => Label;
}
