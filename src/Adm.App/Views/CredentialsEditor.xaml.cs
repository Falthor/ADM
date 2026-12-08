using System.Windows.Controls;

namespace Adm.App.Views;

/// <summary>The "Identifiants" field (see <see cref="ViewModels.CredentialsViewModel"/>).</summary>
public partial class CredentialsEditor : UserControl
{
    public CredentialsEditor()
    {
        InitializeComponent();
    }

    /// <summary>Radio group of this editor, unique per instance.</summary>
    public string GroupName { get; } = "Cred" + Guid.NewGuid().ToString("N");
}
