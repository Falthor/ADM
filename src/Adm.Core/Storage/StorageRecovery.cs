namespace Adm.Core.Storage;

/// <summary>A damaged file replaced by its previous save at start-up: the main window tells the user.</summary>
public sealed record RecoveredFile(string Path, string DamagedCopy, DateTime BackupTime);

public static class StorageRecovery
{
    private static readonly List<RecoveredFile> Files = new();

    /// <summary>Files restored since the last <see cref="Take"/>.</summary>
    public static IReadOnlyList<RecoveredFile> Take()
    {
        lock (Files)
        {
            var list = Files.ToList();
            Files.Clear();
            return list;
        }
    }

    internal static void Add(string path, string damaged, DateTime backupTime)
    {
        lock (Files)
        {
            Files.Add(new RecoveredFile(path, damaged, backupTime));
        }

        Adm.Core.Logging.AdmLog.Error(Adm.Core.Logging.LogCategory.Storage,
            $"Fichier {System.IO.Path.GetFileName(path)} endommagé : remplacé par sa sauvegarde du {backupTime:yyyy-MM-dd HH:mm}, copie endommagée gardée à côté.");
    }
}
