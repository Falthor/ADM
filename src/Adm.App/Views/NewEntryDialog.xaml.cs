using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Adm.App.Infrastructure;
using Adm.App.ViewModels;
using Adm.Core;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.App.Views;

/// <summary>"Nouvelle entrée", like RDM: Recent / All / Session / Folder on the left, templates in a tab.</summary>
public partial class NewEntryDialog : Window
{
    private readonly Workspace _workspace;
    private readonly Func<bool> _manageTemplates;
    private readonly IReadOnlyList<string> _recent;
    private readonly List<TypeItem> _types;

    public NewEntryDialog(Workspace workspace, IReadOnlyList<string> recentTypes, Func<bool> manageTemplates)
    {
        InitializeComponent();
        _workspace = workspace;
        _manageTemplates = manageTemplates;
        _types = BuildTypes();
        _recent = recentTypes.Where(k => _types.Any(t => t.Key == k && t.IsEnabled)).Take(4).ToList();

        CategoryList.ItemsSource = new[]
        {
            new Category("recent", Loc.T("NewEntry_Recent"), "", _recent.Count),
            new Category("all", Loc.T("NewEntry_All"), "", _types.Count),
            new Category("session", Loc.T("NewEntry_Session"), "", _types.Count(t => t.Section == "session")),
            new Category("folder", Loc.T("Dossier"), "", _types.Count(t => t.Section == "folder")),
        };
        CategoryList.SelectedIndex = _recent.Count > 0 ? 0 : 2;
        FillTemplates();
        Loaded += (_, _) => TypeList.Focus();
    }

    public NewEntryChoice? Choice { get; private set; }

    private static List<TypeItem> BuildTypes()
    {
        var session = Loc.T("NewEntry_Session");
        var folder = Loc.T("Dossier");
        var list = new List<TypeItem>
        {
            new(NewEntryChoice.Rdp, "session", "", ThemeManager.Adapt(null), Loc.T("EntryType_Rdp"), $"{session} · {Loc.T("EntryType_RdpSub")}", Loc.T("EntryType_RdpDesc"), true),
            new(NewEntryChoice.Psm, "session", IconGlyphs.Glyph(EntryIcons.Shield), ThemeManager.Adapt("#2B88D8"), Loc.T("EntryType_Psm"), $"{session} · {Loc.T("EntryType_PsmSub")}", Loc.T("EntryType_PsmDesc"), true),
            new(NewEntryChoice.Emergency, "session", "", ThemeManager.IsDark ? "#F0A35E" : "#B4530A", Loc.T("Emergency"), $"{session} · {Loc.T("EntryType_EmergencySub")}", Loc.T("Compte_Local_Emergency_Via_Cyberark_Prochaine"), false),
        };
        foreach (var type in Enum.GetValues<FolderType>())
        {
            list.Add(new TypeItem(
                NewEntryChoice.FolderPrefix + type,
                "folder",
                IconGlyphs.Glyph(EntryIcons.Folder),
                ThemeManager.Adapt(FolderColor(type)),
                Workspace.TypeLabel(type),
                folder,
                Loc.F("EntryType_FolderDesc", Workspace.TypeLabel(type), Workspace.Prefix(type)),
                true));
        }

        return list;
    }

    private static string FolderColor(FolderType type) => type switch
    {
        FolderType.Domain => "#0F6CBD",
        FolderType.Site => "#107C10",
        FolderType.Company => "#8764B8",
        FolderType.Customer => "#B4530A",
        _ => "#616161",
    };

    private void ShowTypes()
    {
        var category = (CategoryList.SelectedItem as Category)?.Key ?? "all";
        var filter = TypeSearch.Text.Trim();
        IEnumerable<TypeItem> items = category switch
        {
            "recent" => _recent.Select(k => _types.First(t => t.Key == k)),
            "session" => _types.Where(t => t.Section == "session"),
            "folder" => _types.Where(t => t.Section == "folder"),
            _ => _types,
        };
        if (filter.Length > 0)
        {
            items = _types.Where(t => t.Title.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
                                      || t.Subtitle.Contains(filter, StringComparison.CurrentCultureIgnoreCase));
        }

        var list = items.ToList();
        SectionTitle.Text = filter.Length > 0 ? Loc.T("NewEntry_SearchResults") : (CategoryList.SelectedItem as Category)?.Label ?? string.Empty;
        TypeList.ItemsSource = list;
        TypeList.SelectedItem = list.FirstOrDefault(t => t.IsEnabled);
    }

    private void OnCategoryChanged(object sender, SelectionChangedEventArgs e) => ShowTypes();

    private void OnTypeSearch(object sender, TextChangedEventArgs e)
    {
        TypeSearchPlaceholder.Visibility = TypeSearch.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowTypes();
    }

    private void OnTypeChanged(object sender, SelectionChangedEventArgs e) =>
        TypeDescription.Text = TypeList.SelectedItem is TypeItem item ? item.Description : string.Empty;

    private void OnTypeDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is TypeItem { IsEnabled: true })
        {
            OnContinue(sender, e);
        }
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (TypesPanel is null)
        {
            return;
        }

        var templates = TemplatesTab.IsChecked == true;
        TypesPanel.Visibility = templates ? Visibility.Collapsed : Visibility.Visible;
        TemplatesPanel.Visibility = templates ? Visibility.Visible : Visibility.Collapsed;
        ManageButton.Visibility = templates ? Visibility.Visible : Visibility.Collapsed;
        FooterHint.Visibility = templates ? Visibility.Collapsed : Visibility.Visible;
    }

    private void FillTemplates()
    {
        var filter = SearchBox.Text.Trim();
        TemplateList.ItemsSource = _workspace.Data.Templates
            .Where(t => filter.Length == 0 || t.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new TemplateRow(
                t,
                t.Name,
                t.PlatformId is null ? Loc.T("NewEntry_InheritsFolder") : _workspace.FindPlatform(t.PlatformId)?.Name ?? t.PlatformId,
                t.Account ?? Loc.T("NewEntry_AnyAccount")))
            .ToList();
        if (TemplateList.Items.Count > 0)
        {
            TemplateList.SelectedIndex = 0;
        }
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => FillTemplates();

    private void OnManageTemplates(object sender, RoutedEventArgs e)
    {
        _manageTemplates();
        FillTemplates();
    }

    private void OnTemplateDoubleClick(object sender, MouseButtonEventArgs e) => OnContinue(sender, e);

    private void OnContinue(object sender, RoutedEventArgs e)
    {
        if (TemplatesTab.IsChecked == true)
        {
            if (TemplateList.SelectedItem is not TemplateRow row)
            {
                MessageBox.Show(this, Loc.T("NewEntry_PickTemplate"), "ADM", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            Choice = new NewEntryChoice(NewEntryChoice.Psm, Template: row.Template);
        }
        else
        {
            if (TypeList.SelectedItem is not TypeItem { IsEnabled: true } item)
            {
                return;
            }

            Choice = item.Key.StartsWith(NewEntryChoice.FolderPrefix, StringComparison.Ordinal)
                && Enum.TryParse<FolderType>(item.Key[NewEntryChoice.FolderPrefix.Length..], out var folderType)
                ? new NewEntryChoice(item.Key, folderType)
                : new NewEntryChoice(item.Key);
        }

        DialogResult = true;
    }

    private sealed record Category(string Key, string Label, string Glyph, int Count);

    private sealed record TypeItem(string Key, string Section, string Glyph, string GlyphColor, string Title, string Subtitle, string Description, bool IsEnabled);

    private sealed record TemplateRow(EntryTemplate Template, string Name, string Platform, string Account);
}
