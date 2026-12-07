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
        if (data.Version > DataFile.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Le fichier {Path} a été créé par une version plus récente de l'application (v{data.Version}).");
        }

        return data;
    }

    public void Save(DataFile data)
    {
        data.Version = DataFile.CurrentVersion;
        JsonFile.Write(Path, data);
    }
}
