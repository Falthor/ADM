using Adm.Core.Models;

namespace Adm.Core.Storage;

/// <summary>Reads the IT configuration. Missing file = no platform, which the UI explains.</summary>
public static class ItConfigStore
{
    public static ItConfig Load(string path)
    {
        var config = JsonFile.Read<ItConfig>(path) ?? new ItConfig();
        foreach (var template in config.Templates)
        {
            template.IsTeam = true;
        }

        return config;
    }
}
