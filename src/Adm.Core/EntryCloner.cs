using System.Text.Json;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.Core;

public static class EntryCloner
{
    /// <summary>Deep copy, used by edit dialogs so Cancel leaves the original untouched.</summary>
    public static T Clone<T>(T entry)
        where T : Entry
    {
        var json = JsonSerializer.Serialize<Entry>(entry, JsonFile.Options);
        return (T)JsonSerializer.Deserialize<Entry>(json, JsonFile.Options)!;
    }
}
