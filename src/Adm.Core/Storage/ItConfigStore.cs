using Adm.Core.Logging;
using Adm.Core.Models;

namespace Adm.Core.Storage;

/// <summary>What happened when the IT configuration was last read (Paramètres › À propos).</summary>
public enum ItConfigState
{
    NotRead,
    Read,
    Missing,
    Error,
}

/// <summary>Reads the IT configuration. Missing file = no platform, which the UI explains. Keys are read whatever their case.</summary>
public static class ItConfigStore
{
    /// <summary>State of the last read.</summary>
    public static ItConfigState LastState { get; private set; } = ItConfigState.NotRead;

    /// <summary>True when the last file read had platforms of the earlier format (onPrem, psmpHost) converted to kinds.</summary>
    public static bool LastWasLegacy { get; private set; }

    /// <summary>Error message of the last read, or empty.</summary>
    public static string LastError { get; private set; } = string.Empty;

    private static string? _logged;

    public static ItConfig Load(string path)
    {
        ItConfig? raw;
        try
        {
            raw = JsonFile.Read<ItConfig>(path);
        }
        catch (Exception ex)
        {
            LastState = ItConfigState.Error;
            LastError = ex.Message;
            AdmLog.Error(LogCategory.Config, "Configuration IT illisible (adm-config.json).", ex);
            throw;
        }

        LastError = string.Empty;
        LastState = raw is null ? ItConfigState.Missing : ItConfigState.Read;
        var config = raw ?? new ItConfig();
        LastWasLegacy = config.Platforms?.Any(p => p is not null && (p.Kind == PlatformKind.OnPrem || (p.Kind != PlatformKind.Psmp && !string.IsNullOrWhiteSpace(p.PsmpHost)))) == true;
        config.Normalize();
        LogOnce(config);
        return config;
    }

    /// <summary>One journal line per distinct result (the file is read several times at start).</summary>
    private static void LogOnce(ItConfig config)
    {
        var kinds = string.Join(", ", config.Platforms.GroupBy(p => p.Kind).Select(g => $"{g.Key.ToString().ToLowerInvariant()} {g.Count()}"));
        var summary = LastState == ItConfigState.Missing
            ? "Configuration IT absente (adm-config.json) : aucune plateforme."
            : $"Configuration IT lue : {config.Platforms.Count} plateforme(s) ({kinds}){(LastWasLegacy ? ", ancien format converti" : string.Empty)}, journal {config.LogRetentionDays} j.";
        if (summary == _logged)
        {
            return;
        }

        _logged = summary;
        AdmLog.Write(LastState == ItConfigState.Missing ? AdmLogLevel.Warn : AdmLogLevel.Info, LogCategory.Config, summary);
    }
}
