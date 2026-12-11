using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Adm.Core;
using Adm.Core.KeePass;
using Adm.Core.Localization;
using Adm.Core.Logging;
using Adm.Core.Models;
using Adm.Core.Storage;

namespace Adm.App.Infrastructure;

/// <summary>One line of a diagnostics card: label and value.</summary>
public sealed record DiagnosticsLine(string Label, string Value, bool IsWarning = false);

/// <summary>A card of Paramètres › À propos ("Configuration IT", "Composants", "Poste").</summary>
public sealed record DiagnosticsSection(string Title, string Glyph, IReadOnlyList<DiagnosticsLine> Lines);

/// <summary>
/// What Paramètres › À propos shows and "Copier les infos de diagnostic" copies: version, IT
/// configuration, components and workstation. The support export (<paramref name="forSupport"/>)
/// leaves out the machine name, the user and the file paths.
/// </summary>
public static class Diagnostics
{
    public static IReadOnlyList<DiagnosticsSection> Sections(Workspace workspace, UserSettings settings, bool? keeperOpen, bool forSupport = false)
    {
        var it = workspace.ItConfig;
        var sections = new List<DiagnosticsSection>();

        var config = new List<DiagnosticsLine>();
        if (!forSupport)
        {
            config.Add(new(Loc.T("About_File"), AppPaths.ItConfigFile));
        }

        config.Add(ItConfigStore.LastState switch
        {
            ItConfigState.Read => new(Loc.T("About_State"), ItConfigStore.LastWasLegacy ? Loc.T("About_ConfigLegacy") : Loc.T("About_ConfigRead")),
            ItConfigState.Missing => new(Loc.T("About_State"), Loc.T("About_ConfigMissing"), true),
            ItConfigState.Error => new(Loc.T("About_State"), Loc.F("About_ConfigError", ItConfigStore.LastError), true),
            _ => new(Loc.T("About_State"), "-"),
        });
        foreach (var kind in new[] { PlatformKind.Psm, PlatformKind.Pvwa, PlatformKind.Psmp, PlatformKind.PrivilegeCloud })
        {
            var platforms = it.Platforms.Where(p => p.Kind == kind).ToList();
            if (platforms.Count > 0)
            {
                config.Add(new(Loc.F("About_PlatformsOf", kind.ToString().ToLowerInvariant()),
                    string.Join(", ", platforms.Select(p => p.Enabled ? p.Id : p.Id + " " + Loc.T("About_Disabled")))));
            }
        }

        if (it.Platforms.Count == 0)
        {
            config.Add(new(Loc.T("About_Platforms"), Loc.T("About_None"), true));
        }

        config.Add(new(Loc.T("About_EmergencySuffix"), string.Join(", ", it.EmergencySafeSuffixes())));
        config.Add(new(Loc.T("About_LogRetention"), Loc.F("About_Days", AdmLog.RetentionDays)));
        if (!string.IsNullOrWhiteSpace(it.SupportEmail))
        {
            config.Add(new(Loc.T("About_SupportEmail"), it.SupportEmail.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(it.SupportUrl))
        {
            config.Add(new(Loc.T("About_SupportUrl"), it.SupportUrl.Trim()));
        }

        sections.Add(new(Loc.T("About_ItConfig"), "", config));

        var components = new List<DiagnosticsLine>
        {
            new(".NET", RuntimeInformation.FrameworkDescription),
            new("WebView2 (Edge)", WebView2Version() is { } webView ? webView : Loc.T("About_Missing"), WebView2Version() is null),
            new(Loc.T("About_RdpClient"), FileVersion(Path.Combine(Environment.SystemDirectory, "mstscax.dll")) ?? Loc.T("About_Missing")),
        };
        var keePass = KeePassLocator.Find(settings.KeePassExePath);
        components.Add(keePass is null
            ? new("KeePass", Loc.T("About_NotFound"))
            : new("KeePass", $"{keePass.Version} · {(keePass.HasPlugin ? Loc.T("About_PluginPresent") : Loc.T("About_PluginMissing"))}", !keePass.HasPlugin));
        components.Add(new("Keeper", keeperOpen switch
        {
            true => Loc.T("About_KeeperOpen"),
            false => Loc.T("About_KeeperClosed"),
            _ => "-",
        }));
        sections.Add(new(Loc.T("About_Components"), "", components));

        var session = Environment.GetEnvironmentVariable("SESSIONNAME") ?? string.Empty;
        var kindOfSession = session.StartsWith("ICA", StringComparison.OrdinalIgnoreCase) ? "Citrix (ICA)"
            : session.StartsWith("RDP", StringComparison.OrdinalIgnoreCase) ? Loc.T("About_SessionRds")
            : Loc.T("About_SessionLocal");
        var workstation = new List<DiagnosticsLine>
        {
            new("Windows", RuntimeInformation.OSDescription),
            new(Loc.T("About_Session"), forSupport ? kindOfSession : $"{kindOfSession} · {Environment.MachineName}"),
            new(Loc.T("About_Language"), Loc.Culture.Name),
            new(Loc.T("About_LogLevel"), AdmLog.LevelText(AdmLog.MinLevel) + (AdmLog.LostLines > 0 ? " · " + Loc.F("About_LostLines", AdmLog.LostLines) : string.Empty), AdmLog.LostLines > 0),
        };
        if (!forSupport)
        {
            workstation.Add(new(Loc.T("About_EntriesFile"), string.IsNullOrWhiteSpace(settings.EntriesPath) ? AppPaths.DefaultEntriesFile : settings.EntriesPath));
            workstation.Add(new(Loc.T("About_LogFolder"), AdmLog.Folder));
        }

        workstation.Add(new(Loc.T("About_BaseId"), workspace.Data.Id == Guid.Empty ? "-" : workspace.Data.Id.ToString("D")));
        sections.Add(new(Loc.T("About_Workstation"), "", workstation));
        return sections;
    }

    /// <summary>"ADM 0.1.0 (dev · abc1234), compilé le …" then each card as text.</summary>
    public static string Build(Workspace workspace, UserSettings settings, bool? keeperOpen, bool forSupport = false)
    {
        var text = new StringBuilder();
        text.AppendLine($"ADM {AppInfo.Version} ({AppInfo.Channel})" + (AppInfo.BuildDate is { } date ? ", " + Loc.F("About_BuiltOn", date.ToString("g", CultureInfo.CurrentCulture)) : string.Empty));
        text.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        foreach (var section in Sections(workspace, settings, keeperOpen, forSupport))
        {
            text.AppendLine();
            text.AppendLine("[" + section.Title + "]");
            foreach (var line in section.Lines)
            {
                text.AppendLine($"{line.Label} : {line.Value}");
            }
        }

        return text.ToString();
    }

    private static string? WebView2Version()
    {
        try
        {
            return Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? FileVersion(string path)
    {
        try
        {
            return File.Exists(path) ? FileVersionInfo.GetVersionInfo(path).FileVersion : null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
