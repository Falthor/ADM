using Adm.Core.Models;

namespace Adm.Core.Storage;

/// <summary>Loads and saves the per-user entries file.</summary>
public sealed class EntryStore
{
    public EntryStore(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public DataFile Load()
    {
        var data = JsonFile.Read<DataFile>(Path) ?? new DataFile();
        if (data.Version < DataFile.CurrentVersion)
        {
            // Version 1 was only used by development builds before the V1 model.
            throw new InvalidDataException(
                $"Le fichier {Path} vient d'une version de développement d'ADM et ne peut pas être repris. Renomme-le pour repartir d'un fichier vide.");
        }

        if (data.Version > DataFile.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Le fichier {Path} a été créé par une version plus récente de l'application (v{data.Version}).");
        }

        data.MigrateFolderVariables();
        return data;
    }

    public void Save(DataFile data)
    {
        data.Version = DataFile.CurrentVersion;
        JsonFile.Write(Path, data);
    }
}
