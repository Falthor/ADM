using Adm.Core.Models;

namespace Adm.Core.Storage;

/// <summary>Reads the IT configuration. Missing file = no platform, which the UI explains.</summary>
public static class ItConfigStore
{
    public static ItConfig Load(string path) => JsonFile.Read<ItConfig>(path) ?? new ItConfig();
}
