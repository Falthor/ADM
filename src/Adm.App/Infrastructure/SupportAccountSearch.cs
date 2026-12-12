using System.Windows;
using Adm.Core;
using Adm.Core.Localization;
using Adm.Core.Pvwa;

namespace Adm.App.Infrastructure;

/// <summary>An account chosen with the search of the "Support account" field, and the text written in the field.</summary>
public sealed record SupportPick(PvwaSupportAccount Account, string Value);

/// <summary>
/// Search of the Windows "Support account" field in CyberArk, through the PVWA SSO session
/// (entries and folders). The main window plugs the PVWA in; the forms only call <see cref="PickAsync"/>.
/// </summary>
public static class SupportAccountSearch
{
    /// <summary>A PVWA SSO session is open.</summary>
    public static Func<bool> IsConnected { get; set; } = () => false;

    /// <summary>Signs in to the PVWA (PingID); argument = PVWA of a "PVWA (SSO)" platform, null = the usual one.</summary>
    public static Func<string?, Task<bool>> SignIn { get; set; } = _ => Task.FromResult(false);

    /// <summary>Accounts whose name starts with the text, in the domain (all when empty), locks not asked yet.</summary>
    public static Func<string, string, CancellationToken, Task<IReadOnlyList<PvwaSupportAccount>>> Search { get; set; } =
        (_, _, _) => Task.FromResult<IReadOnlyList<PvwaSupportAccount>>(Array.Empty<PvwaSupportAccount>());

    /// <summary>Lock of one account (by id).</summary>
    public static Func<string, CancellationToken, Task<PvwaLock>> LockOf { get; set; } = (_, _) => Task.FromResult(PvwaLock.Unknown);

    /// <summary>Yes/no question in ADM's own window.</summary>
    public static Func<string, bool> Confirm { get; set; } = _ => false;

    /// <summary>The platform uses the "PVWA (SSO)" method (its entries need the PVWA anyway).</summary>
    public static Func<string, bool> IsPvwaPlatform { get; set; } = _ => false;

    /// <summary>The PVWA session was opened or closed: the search buttons change look.</summary>
    public static event EventHandler? StateChanged;

    public static void RaiseStateChanged() => StateChanged?.Invoke(null, EventArgs.Empty);

    /// <summary>Domain of the nearest Domain folder above (or the folder itself), empty when none.</summary>
    public static string FolderDomain(Workspace workspace, Guid? parentId)
    {
        var value = workspace.Expand("$DOMAIN_NAME$", parentId, out var missing);
        return missing.Count == 0 ? value.Trim() : string.Empty;
    }

    /// <summary>Tooltip of the search button.</summary>
    public static string ToolTip(string folderDomain, bool pvwaPlatform)
    {
        var scope = folderDomain.Length > 0 ? Loc.F("SupSearch_ScopeDomain", folderDomain) : Loc.T("SupSearch_ScopeAll");
        if (IsConnected())
        {
            return Loc.F("SupSearch_TipConnected", scope);
        }

        return pvwaPlatform ? Loc.F("SupSearch_TipSignInPvwa", scope) : Loc.F("SupSearch_TipSignIn", scope);
    }

    /// <summary>
    /// Opens the search (signing in first: at once for a "PVWA (SSO)" entry, after a question for the
    /// others). Null when cancelled.
    /// </summary>
    public static async Task<SupportPick?> PickAsync(Window? owner, string folderDomain, string currentValue, bool pvwaPlatform, string? pvwaUrl)
    {
        if (!IsConnected())
        {
            if (!pvwaPlatform && !Confirm(Loc.T("SupSearch_AskSignIn")))
            {
                return null;
            }

            if (!await SignIn(pvwaPlatform ? pvwaUrl : null) || !IsConnected())
            {
                return null;
            }
        }

        var dialog = new Views.SupportSearchDialog(folderDomain, InitialText(currentValue), pvwaPlatform ? pvwaUrl : null) { Owner = owner };
        return dialog.ShowDialog() == true ? dialog.Picked : null;
    }

    /// <summary>Text put in the search: the account typed in the field, without its domain; nothing for a variable.</summary>
    public static string InitialText(string currentValue)
    {
        var (name, _) = PvwaSupport.SplitAccount(currentValue);
        return name.Contains('$') ? string.Empty : name;
    }
}
