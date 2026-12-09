using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Adm.App.ViewModels;

namespace Adm.App.Views;

/// <summary>History tab (see <see cref="HistoryTabViewModel"/>).</summary>
public partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
    }

    private void OnRowRightClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: RecentRow row } line && DataContext is HistoryTabViewModel history)
        {
            HistoryMenu.Build(history.Main, row, line).IsOpen = true;
            e.Handled = true;
        }
    }
}
