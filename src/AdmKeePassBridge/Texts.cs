using System.Collections.Generic;

namespace AdmKeePassBridge
{
    /// <summary>
    /// The plugin's few texts in French and English. ADM sends its interface language with
    /// each request, so the plugin speaks the same language as ADM.
    /// </summary>
    internal static class Texts
    {
        private static readonly Dictionary<string, string[]> All = new Dictionary<string, string[]>
        {
            // key: { French, English }
            { "InvalidId", new[] { "Identifiant d'entrée KeePass invalide.", "Invalid KeePass entry identifier." } },
            { "NotFound", new[] { "Entrée introuvable dans KeePass. Choisis-la de nouveau dans Paramètres > Connexion PSM.", "Entry not found in KeePass. Pick it again in Settings > PSM connection." } },
            { "Cancelled", new[] { "Sélection annulée.", "Selection cancelled." } },
            { "ClientRefused", new[] { "Client refusé : seul ADM peut interroger ce plugin.", "Client refused: only ADM may query this plugin." } },
            { "UnknownRequest", new[] { "Requête inconnue.", "Unknown request." } },
            { "StillLocked", new[] { "KeePass est resté verrouillé (déverrouillage annulé).", "KeePass stayed locked (unlock cancelled)." } },
            { "UnlockTimeout", new[] { "KeePass n'a pas été déverrouillé à temps.", "KeePass was not unlocked in time." } },
            { "PickTitle", new[] { "ADM - choisir l'entrée PSM", "ADM - choose the PSM entry" } },
            { "Cancel", new[] { "Annuler", "Cancel" } },
            { "Search", new[] { "Rechercher", "Search" } },
        };

        /// <summary>"fr" or "en"; set from each request.</summary>
        public static string Language { get; set; } = "fr";

        public static string T(string key)
        {
            string[] values;
            return All.TryGetValue(key, out values) ? values[Language == "en" ? 1 : 0] : key;
        }
    }
}
