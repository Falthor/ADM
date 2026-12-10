using System.Windows;
using System.Windows.Controls;
using Adm.App.ViewModels;

namespace Adm.App.Views;

/// <summary>"Exporter" tab (see <see cref="ExportTabViewModel"/>). Code-behind only passes the two password boxes.</summary>
public partial class ExportView : UserControl
{
    public ExportView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is ExportTabViewModel vm)
            {
                PasswordBox1.Password = vm.ExportPassword;
                PasswordBox2.Password = vm.ExportPasswordConfirm;
            }
        };
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ExportTabViewModel vm)
        {
            vm.ExportPassword = PasswordBox1.Password;
            vm.ExportPasswordConfirm = PasswordBox2.Password;
        }
    }
}
