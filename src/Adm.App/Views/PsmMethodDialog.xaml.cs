using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>A way for ADM to get the PSM login of a platform: one tile in step 1.</summary>
public enum PsmMethod
{
    KeePass,
    Keeper,
    Manual,

    /// <summary>"PVWA (SSO)": no PSM login, the PVWA opens the session with a support account of the vault. No step 2.</summary>
    Pvwa,
}

/// <summary>
/// "Méthode de connexion PSM" (Settings &gt; Connexion PSM &gt; Configurer…). Step 1: one tile per
/// method, with its state (available or not, and why). Step 2: the settings of the chosen method.
/// Changing the method asks first, because what the old one had is removed on save.
/// </summary>
public partial class PsmMethodDialog : Window
{
    private const double TileWidth = 236;
    private const double TileHeight = 188;

    private readonly string _platformName;
    private readonly string _pvwaUrl;
    private readonly PsmMethod? _current;
    private readonly bool _currentHasConfiguration;
    private readonly string _keePassExePath;
    private readonly IReadOnlyList<KeePassCredentialChoice> _choices;
    private readonly Dictionary<PsmMethod, Border> _tiles = new();
    private readonly string _keeperEmail;
    private readonly string? _keeperOpenAs;
    private string? _credentialId;
    private PsmMethod? _selected;
    private bool _onSettings;

    /// <param name="choices">Identifiants of Paramètres &gt; KeePass and Keeper (as being edited), grouped by base.</param>
    /// <param name="keeperEmail">Keeper account of Paramètres &gt; Keeper (shown on the tile).</param>
    public PsmMethodDialog(Platform platform, PsmLoginMode mode, string? credentialId, string manualLogin, bool hasConfiguration,
        string keePassExePath, IReadOnlyList<KeePassCredentialChoice> choices, string keeperEmail = "", string? keeperOpenAs = null)
    {
        _keeperOpenAs = keeperOpenAs;
        InitializeComponent();
        _platformName = platform.Name;
        _pvwaUrl = platform.PvwaUrl.Trim();
        Title = Loc.T("PsmM_Title");
        PlatformText.Text = platform.PsmHost.Length > 0 ? $"{platform.Name} · {platform.PsmHost}" : platform.Name;
        _current = MethodOf(mode);
        _currentHasConfiguration = hasConfiguration;
        _keePassExePath = keePassExePath;
        _choices = choices;
        _keeperEmail = keeperEmail.Trim();
        _credentialId = credentialId;
        _selected = _current;
        ManualLoginBox.Text = mode == PsmLoginMode.Manual ? manualLogin : string.Empty;

        BuildTiles();
        ShowPage(settings: false);
    }

    /// <summary>The result: KeePass Identifiants, Saisie manuelle or PVWA.</summary>
    public PsmLoginMode Mode => _selected switch
    {
        PsmMethod.Manual => PsmLoginMode.Manual,
        PsmMethod.Pvwa => PsmLoginMode.Pvwa,
        PsmMethod.KeePass when SelectedCredentialId is not null => PsmLoginMode.KeePass,
        PsmMethod.Keeper when SelectedCredentialId is not null => PsmLoginMode.Keeper,
        _ => PsmLoginMode.None,
    };

    /// <summary>"Gérer…" was clicked on Keeper Identifiants: Paramètres &gt; Keeper is wanted.</summary>
    public bool ManageKeeper => ManageRequested && _selected == PsmMethod.Keeper;

    /// <summary>Identifiants chosen (also given back with "Gérer…").</summary>
    public string? CredentialId => SelectedCredentialId;

    /// <summary>"Gérer…" was clicked: the dialog closed to show Paramètres &gt; KeePass.</summary>
    public bool ManageRequested { get; private set; }

    private string? SelectedCredentialId => (CredentialBox.SelectedItem as KeePassCredentialChoice)?.Id;

    public string ManualLogin => Mode == PsmLoginMode.Manual ? ManualLoginBox.Text.Trim() : string.Empty;

    public static PsmMethod? MethodOf(PsmLoginMode mode) => mode switch
    {
        PsmLoginMode.KeePass => PsmMethod.KeePass,
        PsmLoginMode.Keeper => PsmMethod.Keeper,
        PsmLoginMode.Manual => PsmMethod.Manual,
        PsmLoginMode.Pvwa => PsmMethod.Pvwa,
        _ => null,
    };

    /// <summary>Name shown for a method (tiles, rows, confirmation).</summary>
    public static string NameOf(PsmMethod method) => method switch
    {
        PsmMethod.KeePass => "KeePass",
        PsmMethod.Keeper => "Keeper",
        PsmMethod.Pvwa => "PVWA (SSO)",
        _ => Loc.T("PsmM_Manual"),
    };

    /// <summary>Icon glyph (Segoe MDL2 Assets) of a method.</summary>
    public static string GlyphOf(PsmMethod method) => method switch
    {
        PsmMethod.KeePass => "",
        PsmMethod.Pvwa => "",
        PsmMethod.Keeper => "\uE72E",
        _ => "",
    };

    /// <summary>Icon color and badge background of a method, for the current theme.</summary>
    public static (Brush Fg, Brush Bg) ColorsOf(PsmMethod method)
    {
        static Brush Res(string key) => Application.Current?.TryFindResource(key) as Brush ?? Brushes.Gray;
        return method switch
        {
            PsmMethod.KeePass => (Res("Success"), Res("SuccessPillBg")),
            PsmMethod.Keeper => ThemeManager.IsDark
                ? (Frozen("#F2C94C"), Frozen("#3D3522"))
                : (Frozen("#A07800"), Frozen("#FBF0C8")),
            PsmMethod.Pvwa => ThemeManager.IsDark
                ? (Frozen("#C69CFF"), Frozen("#352A45"))
                : (Frozen("#7A3EC8"), Frozen("#EFE4FB")),
            _ => (Res("AccentText"), Res("ManualPillBg")),
        };
    }

    private static Brush Frozen(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }

    private Brush Res(string key) => TryFindResource(key) as Brush ?? Brushes.Gray;

    // ---- Step 1: tiles ----

    private void BuildTiles()
    {
        TilesPanel.Children.Clear();
        _tiles.Clear();
        var keePass = KeePassLocator.Find(_keePassExePath);
        var keePassState = keePass is null
            ? (Loc.T("PsmM_KeePassMissing"), "Danger", false)
            : (keePass.Version.Length > 0 ? Loc.F("KeePass_Detected", keePass.Version) : Loc.T("KeePass_DetectedNoVersion"), "Success", true);
        AddTile(PsmMethod.KeePass, Loc.T("PsmM_KeePassText"), keePassState.Item1, keePassState.Item2, keePassState.Item3,
            keePass is null ? Loc.T("PsmM_Rescan") : null);
        AddTile(PsmMethod.Keeper, Loc.T("PsmM_KeeperText"),
            _keeperEmail.Length > 0 ? _keeperEmail : Loc.T("PsmM_KeeperNoEmail"), _keeperEmail.Length > 0 ? "Success" : "TextMuted", true, null);
        AddTile(PsmMethod.Manual, Loc.T("PsmM_ManualText"), Loc.T("PsmM_ManualState"), "TextMuted", true, null);
        if (Uri.TryCreate(_pvwaUrl, UriKind.Absolute, out var pvwa))
        {
            AddTile(PsmMethod.Pvwa, Loc.T("PsmM_PvwaText"), pvwa.Host, "Success", true, null);
        }
        else
        {
            AddTile(PsmMethod.Pvwa, Loc.T("PsmM_PvwaText"), Loc.T("PsmM_PvwaNoUrl"), "TextMuted", false, null);
        }

        TilesPanel.Children.Add(new Border
        {
            Width = TileWidth,
            Height = TileHeight,
            Margin = new Thickness(0, 0, 14, 14),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.5),
            BorderBrush = new VisualBrush
            {
                Visual = new Rectangle
                {
                    StrokeDashArray = new DoubleCollection { 4, 3 },
                    Stroke = Res("CardBorder"),
                    StrokeThickness = 1.5,
                    Width = TileWidth,
                    Height = TileHeight,
                    RadiusX = 8,
                    RadiusY = 8,
                },
            },
            Child = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16),
                Children =
                {
                    new TextBlock { Text = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 22, Foreground = Res("TextMuted"), HorizontalAlignment = HorizontalAlignment.Center },
                    new TextBlock { Text = Loc.T("PsmM_More"), FontSize = 12, Foreground = Res("TextMuted"), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 8, 0, 0) },
                },
            },
        });
        RefreshTiles();
    }

    private void AddTile(PsmMethod method, string description, string state, string stateBrush, bool available, string? rescan)
    {
        var (fg, bg) = ColorsOf(method);
        var top = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Opacity = available ? 1 : 0.4 };
        top.Children.Add(new Border
        {
            Width = 52,
            Height = 52,
            CornerRadius = new CornerRadius(10),
            Background = bg,
            Margin = new Thickness(0, 8, 0, 0),
            Child = new TextBlock { Text = GlyphOf(method), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 26, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        });
        top.Children.Add(new TextBlock { Text = NameOf(method), FontWeight = FontWeights.SemiBold, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) });
        top.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 12,
            Foreground = Res("TextMuted"),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
        });

        var bottom = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
        var stateLine = new TextBlock { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        if (stateBrush != "TextMuted")
        {
            stateLine.Inlines.Add(new System.Windows.Documents.Run("● "));
        }

        stateLine.Inlines.Add(new System.Windows.Documents.Run(state));
        stateLine.SetResourceReference(TextBlock.ForegroundProperty, stateBrush);
        bottom.Children.Add(stateLine);
        if (rescan is not null)
        {
            var link = new Button { Content = "↻ " + rescan, FontSize = 12, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            link.SetResourceReference(StyleProperty, "LinkButton");
            link.Click += (_, _) => BuildTiles();
            bottom.Children.Add(link);
        }

        var radio = new Ellipse { Width = 14, Height = 14, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = available ? Visibility.Visible : Visibility.Collapsed };
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(bottom, 1);
        grid.Children.Add(top);
        grid.Children.Add(bottom);
        grid.Children.Add(radio);
        if (method == _current)
        {
            grid.Children.Add(CurrentPill());
        }

        var tile = new Border
        {
            Width = TileWidth,
            Height = TileHeight,
            Margin = new Thickness(0, 0, 14, 14),
            Padding = new Thickness(12, 12, 12, 14),
            CornerRadius = new CornerRadius(8),
            Child = grid,
            Tag = radio,
            BorderThickness = new Thickness(1),
            BorderBrush = Res("CardBorder"),
            Background = Res("CardBg"),
            IsEnabled = available,
            Cursor = available ? Cursors.Hand : Cursors.Arrow,
            ToolTip = available ? null : state,
        };
        ToolTipService.SetShowOnDisabled(tile, true);
        tile.MouseLeftButtonUp += (_, _) => Select(method);
        tile.MouseLeftButtonDown += (_, e) =>
        {
            if (e.ClickCount == 2)
            {
                Select(method);
                OnNext(this, new RoutedEventArgs());
            }
        };

        if (available)
        {
            _tiles[method] = tile;
        }
        else if (rescan is not null)
        {
            // A disabled Border ignores clicks, but the rescan link must stay clickable.
            tile.IsEnabled = true;
        }

        TilesPanel.Children.Add(tile);
    }

    private Border CurrentPill()
    {
        var pill = new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(7, 1, 8, 2),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Background = Res("ManualPillBg"),
            Child = new TextBlock { Text = "✓ " + Loc.T("PsmM_Current"), FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Res("AccentText") },
        };
        return pill;
    }

    private void Select(PsmMethod method)
    {
        if (!_tiles.ContainsKey(method))
        {
            return;
        }

        _selected = method;
        RefreshTiles();
    }

    private void RefreshTiles()
    {
        foreach (var (method, tile) in _tiles)
        {
            var on = method == _selected;
            tile.BorderThickness = new Thickness(on ? 2 : 1);
            tile.BorderBrush = Res(Brush(on, "Accent", "CardBorder"));
            tile.Background = Res(Brush(on, "SelectedBg", "CardBg"));
            if (tile.Tag is Ellipse radio)
            {
                radio.Stroke = Res(Brush(on, "Accent", "TextFaint"));
                radio.Fill = on
                    ? Dot(((SolidColorBrush)Res("Accent")).Color)
                    : Brushes.Transparent;
            }
        }

        NextButton.IsEnabled = _selected is not null && _tiles.ContainsKey(_selected.Value);
        if (!_onSettings)
        {
            // PVWA (SSO) has no step 2: saved from the tiles.
            var direct = _selected == PsmMethod.Pvwa;
            NextButton.Visibility = direct ? Visibility.Collapsed : Visibility.Visible;
            NextButton.IsDefault = !direct;
            SaveButton.Visibility = direct ? Visibility.Visible : Visibility.Collapsed;
            SaveButton.IsDefault = direct;
            SaveButton.IsEnabled = direct;
            FooterHint.Text = direct ? Loc.T("PsmM_PvwaNoStep2") : Loc.T("PsmM_DoubleClickHint");
            ShowSteps();
        }
    }

    /// <summary>Filled center of a checked radio circle.</summary>
    private static Brush Dot(Color color) => new RadialGradientBrush
    {
        GradientStops = { new GradientStop(color, 0.38), new GradientStop(Colors.Transparent, 0.46) },
    };

    // ---- Navigation ----

    private void ShowPage(bool settings)
    {
        _onSettings = settings;
        TilesPage.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        SettingsPage.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        FooterHint.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        NextButton.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        NextButton.IsDefault = !settings;
        SaveButton.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        SaveButton.IsDefault = settings;
        ShowSteps();
        if (settings)
        {
            ShowSettings();
        }
    }

    private void ShowSteps()
    {
        StepsPanel.Children.Clear();
        var second = _onSettings && _selected is { } m ? Loc.F("PsmM_StepSettingsOf", NameOf(m))
            : _selected == PsmMethod.Pvwa ? Loc.T("PsmM_PvwaNoSettings") : Loc.T("PsmM_StepSettings");
        var names = new[] { Loc.T("PsmM_StepMethod"), second };
        for (var i = 0; i < names.Length; i++)
        {
            if (i > 0)
            {
                StepsPanel.Children.Add(new Border { Width = 30, Height = 1, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center, Background = Res("CardBorder") });
            }

            var current = _onSettings ? 1 : 0;
            var done = i < current;
            var now = i == current;
            StepsPanel.Children.Add(new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Margin = new Thickness(0, 0, 8, 0),
                Background = done ? Res("Success") : now ? Res("Accent") : Brushes.Transparent,
                BorderBrush = done || now ? Brushes.Transparent : Res("TextFaint"),
                BorderThickness = new Thickness(1.5),
                Child = new TextBlock
                {
                    Text = done ? "✓" : (i + 1).ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Foreground = done || now ? Res("AccentFg") : Res("TextMuted"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            });
            StepsPanel.Children.Add(new TextBlock
            {
                Text = names[i],
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = now ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Res(Brush(now, "Text", "TextSoft")),
            });
        }
    }

    private void OnNext(object sender, RoutedEventArgs e)
    {
        if (_onSettings || _selected is not { } method || !_tiles.ContainsKey(method))
        {
            return;
        }

        if (!ConfirmSwitch(method))
        {
            return;
        }

        if (method == PsmMethod.Pvwa)
        {
            DialogResult = true;
            return;
        }

        ShowPage(settings: true);
    }

    /// <summary>Asks before replacing a configured method (its settings are removed on save).</summary>
    private bool ConfirmSwitch(PsmMethod method) =>
        _current is not { } old || old == method || !_currentHasConfiguration
        || TopWindow.Show(Loc.F("PsmM_SwitchConfirm", NameOf(old), NameOf(method), _platformName), "ADM",
            MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;

    private void OnBack(object sender, RoutedEventArgs e) => ShowPage(settings: false);

    // ---- Step 2: settings ----

    private void ShowSettings()
    {
        if (_selected is not { } method)
        {
            return;
        }

        var (fg, bg) = ColorsOf(method);
        SettingsBadge.Background = bg;
        SettingsGlyph.Text = GlyphOf(method);
        SettingsGlyph.Foreground = fg;
        SettingsTitle.Text = Loc.F("PsmM_SettingsTitle", NameOf(method));
        SettingsSubtitle.Text = Loc.F("PsmM_ForPlatform", _platformName);
        var keeper = method == PsmMethod.Keeper;
        KeePassSettings.Visibility = method is PsmMethod.KeePass or PsmMethod.Keeper ? Visibility.Visible : Visibility.Collapsed;
        if (KeePassSettings.Visibility == Visibility.Visible)
        {
            // Same Identifiants field: the KeePass bases, or the Keeper vault.
            var choices = _choices.Where(c => c.IsKeeper == keeper).ToList();
            var keep = (CredentialBox.SelectedItem as KeePassCredentialChoice)?.Id ?? _credentialId;
            CredentialBox.ItemsSource = KeePassCredentialChoice.Grouped(choices);
            CredentialBox.SelectedItem = choices.FirstOrDefault(c => c.Id == keep);
            CredentialLabel.Text = Loc.T(keeper ? "Keeper_CredLabel" : "KpCred_Label");
            NoCredentialText.Text = Loc.T(keeper ? "Keeper_NoCredential" : "PsmM_NoCredential");
            NoCredentialText.Visibility = choices.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            CredentialHint.Text = Loc.T(keeper ? "Keeper_CredentialHint" : "PsmM_CredentialHint");
        }

        KeeperStateBand.Visibility = keeper ? Visibility.Visible : Visibility.Collapsed;
        if (keeper)
        {
            // Connected (green) or not yet (vault opened by SSO at the first connection); then pick Identifiants below.
            var open = _keeperOpenAs is not null;
            var hasChoices = _choices.Any(c => c.IsKeeper);
            var brush = open ? "Success" : "Accent";
            var band = open ? "SuccessBandBg" : "ManualBandBg";
            KeeperStateBand.SetResourceReference(Border.BorderBrushProperty, brush);
            KeeperStateBand.SetResourceReference(Border.BackgroundProperty, band);
            KeeperStateGlyph.SetResourceReference(TextBlock.ForegroundProperty, brush);
            KeeperStateGlyph.Text = open ? "\uE73E" : "\uE946";
            KeeperStateTitle.Text = open ? Loc.F("Keeper_Step2Open", _keeperOpenAs) : Loc.T("Keeper_Step2Closed");
            KeeperStateText.Text = Loc.T(hasChoices ? "Keeper_Step2Pick" : "Keeper_Step2Create");
        }

        ManualSettings.Visibility = method == PsmMethod.Manual ? Visibility.Visible : Visibility.Collapsed;
        RefreshSettings();
        if (method == PsmMethod.Manual)
        {
            Dispatcher.BeginInvoke(() => ManualLoginBox.Focus());
        }
    }

    private void OnCredentialChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CredentialBox.SelectedItem is KeePassCredentialChoice choice)
        {
            _credentialId = choice.Id;
        }

        RefreshSettings();
    }

    private void OnManualLoginChanged(object sender, TextChangedEventArgs e) => RefreshSettings();

    private void RefreshSettings()
    {
        if (SaveButton is null || CredentialBox is null)
        {
            return;
        }

        SaveButton.IsEnabled = _selected switch
        {
            PsmMethod.KeePass or PsmMethod.Keeper => SelectedCredentialId is not null,
            PsmMethod.Manual => ManualLoginBox.Text.Trim().Length > 0,
            _ => false,
        };
    }

    /// <summary>"Gérer…": closes, and Paramètres shows its KeePass page (on the chosen Identifiants).</summary>
    private void OnManage(object sender, RoutedEventArgs e)
    {
        ManageRequested = true;
        DialogResult = false;
    }

    /// <summary>Theme resource name (not a localized text).</summary>
    private static string Brush(bool condition, string whenTrue, string whenFalse) => condition ? whenTrue : whenFalse;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (!_onSettings)
        {
            OnNext(sender, e);
            return;
        }

        if (SaveButton.IsEnabled)
        {
            DialogResult = true;
        }
    }
}
