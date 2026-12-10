using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>System a user variable is meant for: lists it in the Windows or the Linux account fields.</summary>
public enum VariableSystem
{
    Windows,
    Linux,
}

/// <summary>A variable defined by the user in the settings (like RDM), used as $NAME$ in entries.</summary>
public sealed class UserVariable
{
    /// <summary>Name without the $ signs, e.g. SUPPORT_WIN.</summary>
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    /// <summary>Windows (support account of PSM-RDP) or Linux ("compte#adresse" of PSM-SSH). Old files: Windows.</summary>
    public VariableSystem System { get; set; } = VariableSystem.Windows;

    [JsonIgnore]
    public string Token => $"${Name}$";

    public UserVariable Clone() => (UserVariable)MemberwiseClone();
}
