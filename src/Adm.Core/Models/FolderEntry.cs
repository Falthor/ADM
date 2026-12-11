using System.Text.Json.Serialization;

namespace Adm.Core.Models;

/// <summary>Folder types, as in RDM. The type gives the prefix of the folder's variables ($DOMAIN_NAME$…).</summary>
public enum FolderType
{
    Folder,
    Domain,
    Site,
    Company,
    Customer,

    /// <summary>vCenters: only a "vSphere" section (Compte vSphere), given to the vSphere entries below.</summary>
    VSphere,
}

/// <summary>
/// A folder, with color and icon, a type, custom fields its children can use, and optionally
/// a CyberArk platform that its connections inherit unless they choose another one.
/// </summary>
public sealed class FolderEntry : Entry
{
    /// <summary>Number of custom fields, as in RDM.</summary>
    public const int CustomFieldCount = 5;

    /// <summary>Icon color as #RRGGBB; empty = the default folder color.</summary>
    public string Color { get; set; } = string.Empty;

    public FolderType FolderType { get; set; } = FolderType.Folder;

    /// <summary>Optional platform inherited by connections set to "inherit".</summary>
    public string? PlatformId { get; set; }

    /// <summary>Optional support account given to the PSM-RDP entries below that leave theirs empty.</summary>
    public string SupportAccount { get; set; } = string.Empty;

    /// <summary>Optional "compte # adresse" given to the PSM-SSH entries below that leave theirs empty ("lin_ops#012345_P").</summary>
    public string SshAccount { get; set; } = string.Empty;

    /// <summary>vSphere folders only: account given to the vSphere entries below that leave theirs empty ("svc_vc@vsphere.example").</summary>
    public string VSphereAccount { get; set; } = string.Empty;

    /// <summary>Default RDP settings for the entries below (mockup tab "Paramètres RDP par défaut"); null = inherit from the parent folder.</summary>
    public RdpOptions? DefaultRdpOptions { get; set; }

    /// <summary>Custom fields 1 to 5 (RDM "Informations / Champs personnalisés"), always 5 items.</summary>
    public List<CustomField> CustomFields
    {
        get => _customFields;
        set
        {
            _customFields = (value ?? new()).Take(CustomFieldCount).ToList();
            while (_customFields.Count < CustomFieldCount)
            {
                _customFields.Add(new CustomField());
            }
        }
    }

    private List<CustomField> _customFields = Enumerable.Range(0, CustomFieldCount).Select(_ => new CustomField()).ToList();

    /// <summary>Credentials given to the RDP entries below set to "Hérité"; null = take the parent's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CredentialSettings? Credentials { get; set; }

    /// <summary>
    /// Folder variables from earlier test builds. Moved to <see cref="DataFile.Variables"/>
    /// when the file is loaded, never written back.
    /// </summary>
    [JsonPropertyName("variables")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? LegacyVariables { get; set; }
}

/// <summary>A custom field: a title for the user, and the value given to $CUSTOM_FIELDn$.</summary>
public sealed class CustomField
{
    public string Title { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}
