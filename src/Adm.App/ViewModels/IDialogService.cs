using Adm.Core.Models;

namespace Adm.App.ViewModels;

public interface IDialogService
{
    /// <summary>Edits a copy of the entry; returns the edited copy, or null on cancel.</summary>
    PsmServerEntry? EditPsmServer(PsmServerEntry entry);

    PsmConnectionEntry? EditConnection(PsmConnectionEntry entry, IReadOnlyList<PsmServerEntry> psmServers);

    UserSettings? EditSettings(UserSettings settings);

    bool Confirm(string message);

    void ShowError(string message);
}
