using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>A variable defined by the user in the settings (like RDM), used as $NAME$ in entries.</summary>
public sealed class UserVariable
{
    /// <summary>Name without the $ signs, e.g. SUPPORT_WIN.</summary>
    public string Name { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    [JsonIgnore]
    public string Token => $"${Name}$";

    public UserVariable Clone() => (UserVariable)MemberwiseClone();
}
