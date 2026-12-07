using Adm.Core.Models;

namespace Adm.Core.Storage;

public sealed class SettingsStore
{
    public SettingsStore(string path)
    {
        Path = path;
    }

    public string Path { get; }

    public UserSettings Load() => JsonFile.Read<UserSettings>(Path) ?? new UserSettings();

    public void Save(UserSettings settings) => JsonFile.Write(Path, settings);
}
