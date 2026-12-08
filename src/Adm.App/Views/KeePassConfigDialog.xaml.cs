using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Adm.Core.Localization;
using Adm.Core.Models;

namespace Adm.App.Views;

/// <summary>
/// "Configurer KeePass – plateforme": "Automatique : une entrée précise" (chosen with Parcourir…)
/// or "Toujours demander avec la liste" (the KeePass list opens at each connection).
/// </summary>
public partial class KeePassConfigDialog : Window
{
    private readonly Func<string?, Task<KeePassEntryRef?>> _browse;
    private KeePassEntryRef? _entry;

    /// <param name="browse">Opens the KeePass entry list (current UUID given); null = cancelled.</param>
    public KeePassConfigDialog(string platformName, PsmLoginMode mode, KeePassEntryRef? entry, Func<string?, Task<KeePassEntryRef?>> browse)
    {
        InitializeComponent();
        Title = Loc.F("KpCfg_Title", platformName);
        _browse = browse;
        _entry = entry;
        if (mode == PsmLoginMode.KeePassList)
        {
            ListRadio.IsChecked = true;
        }
        else
        {
            SpecificRadio.IsChecked = true;
        }

        Refresh();
    }

    public PsmLoginMode Mode => ListRadio.IsChecked == true ? PsmLoginMode.KeePassList : PsmLoginMode.KeePass;

    /// <summary>The chosen entry (specific mode only).</summary>
    public KeePassEntryRef? Entry => Mode == PsmLoginMode.KeePass ? _entry : null;

    private void OnSpecificCard(object sender, MouseButtonEventArgs e) => SpecificRadio.IsChecked = true;

    private void OnListCard(object sender, MouseButtonEventArgs e) => ListRadio.IsChecked = true;

    private void OnModeChanged(object sender, RoutedEventArgs e) => Refresh();

    private void Refresh()
    {
        if (EntryText is null || OkButton is null)
        {
            return;
        }

        var specific = SpecificRadio.IsChecked == true;
        Highlight(SpecificCard, specific);
        Highlight(ListCard, !specific);
        EntryText.Text = _entry is null ? Loc.T("KpCfg_NoEntry") : _entry.Path.Replace("\\", " › ", StringComparison.Ordinal);
        EntryText.SetResourceReference(TextBlock.ForegroundProperty, Brush(_entry is null, "TextMuted", "Text"));
        EntryGlyph.Visibility = _entry is null ? Visibility.Collapsed : Visibility.Visible;
        OkButton.IsEnabled = !specific || _entry is not null;
    }

    /// <summary>Theme resource name (not a localized text).</summary>
    private static string Brush(bool condition, string whenTrue, string whenFalse) => condition ? whenTrue : whenFalse;

    private static void Highlight(Border card, bool on)
    {
        card.SetResourceReference(Border.BorderBrushProperty, Brush(on, "Accent", "CardBorder"));
        if (on)
        {
            card.SetResourceReference(Border.BackgroundProperty, "SelectedBg");
        }
        else
        {
            card.Background = System.Windows.Media.Brushes.Transparent;
        }
    }

    private async void OnBrowse(object sender, RoutedEventArgs e)
    {
        SpecificRadio.IsChecked = true;
        BrowseButton.IsEnabled = false;
        try
        {
            if (await _browse(_entry?.Uuid) is { } picked)
            {
                _entry = picked;
                Refresh();
            }
        }
        finally
        {
            BrowseButton.IsEnabled = true;
            Activate();
        }
    }

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
