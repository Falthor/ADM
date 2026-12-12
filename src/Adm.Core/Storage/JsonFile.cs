using System.Text.Json;
using System.Text.Json.Serialization;

namespace Adm.Core.Storage;

internal static class JsonFile
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Files written by hand (adm-config.json): "PsmHost" or "psmhost" are read as "psmHost".
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// Reads a file; when it is damaged (not valid JSON) and its ".bak" (previous save) is readable,
    /// the damaged file is kept aside as ".damaged-…" and the backup takes its place (see <see cref="StorageRecovery"/>).
    /// </summary>
    public static T? Read<T>(string path)
    {
        if (!File.Exists(path))
        {
            return default;
        }

        try
        {
            return Parse<T>(path);
        }
        catch (JsonException)
        {
            // Not in an exception filter: the filter would run before the file is closed (Windows then refuses to move it).
            if (TryRestore<T>(path, out var restored))
            {
                return restored;
            }

            throw;
        }
    }

    private static T? Parse<T>(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, Options);
    }

    private static bool TryRestore<T>(string path, out T? restored)
    {
        restored = default;
        var backup = path + ".bak";
        try
        {
            if (!File.Exists(backup))
            {
                return false;
            }

            restored = Parse<T>(backup);
            var damaged = $"{path}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            File.Move(path, damaged);
            File.Copy(backup, path);
            StorageRecovery.Add(path, damaged, File.GetLastWriteTime(backup));
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Writes to a temp file then swaps it in, so a crash never leaves a half-written file.</summary>
    public static void Write<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);

        var temp = path + ".tmp";
        using (var stream = File.Create(temp))
        {
            JsonSerializer.Serialize(stream, value, Options);
        }

        if (File.Exists(path))
        {
            File.Replace(temp, path, path + ".bak");
        }
        else
        {
            File.Move(temp, path);
        }
    }
}
