using Adm.Core.Models;

namespace Adm.Core.Storage;

/// <summary>Reads the IT configuration. Missing file = no platform, which the UI explains. Keys are read whatever their case.</summary>
public static class ItConfigStore
{
    public static ItConfig Load(string path) => (JsonFile.Read<ItConfig>(path) ?? new ItConfig()).Normalize();
}
