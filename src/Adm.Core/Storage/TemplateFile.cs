using System.Text.Json;
using Adm.Core.Models;
using Adm.Core.Localization;

namespace Adm.Core.Storage;

/// <summary>A template exported to share with a colleague.</summary>
public static class TemplateFile
{
    public static void Write(string path, EntryTemplate template) =>
        File.WriteAllText(path, JsonSerializer.Serialize(template, JsonFile.Options));

    /// <summary>Reads a template as a new, personal one.</summary>
    public static EntryTemplate Read(string path)
    {
        var template = JsonSerializer.Deserialize<EntryTemplate>(File.ReadAllText(path), JsonFile.Options)
            ?? throw new JsonException(Loc.T("Error_EmptyFile"));
        template.Id = Guid.NewGuid();
        return template;
    }
}
