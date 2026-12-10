using System.Windows.Controls;
using System.Windows.Input;
using Adm.App.ViewModels;

namespace Adm.App.Views;

/// <summary>"Emergency" tab (see <see cref="EmergencyTabViewModel"/>): Enter in the box searches.</summary>
public partial class EmergencyView : UserControl
{
    public EmergencyView()
    {
        InitializeComponent();
        Loaded += (_, _) => SearchBox.Focus();
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is EmergencyTabViewModel vm && vm.SearchCommand.CanExecute(null))
        {
            vm.SearchCommand.Execute(null);
            e.Handled = true;
        }
    }
}
