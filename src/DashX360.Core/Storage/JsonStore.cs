using System.Text.Json;

namespace DashX360.Core.Storage;

public sealed class JsonStore(string folder)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly Lock _writing = new();

    public static string DefaultFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "DashX360");

    public T? Read<T>(string name) where T : class
    {
        var path = Path.Combine(folder, name);
        if (!File.Exists(path)) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
        }
        catch (JsonException)
        {
            File.Move(path, path + ".damaged", overwrite: true); // keep it for inspection and start fresh
            return null;
        }
    }

    public void DeleteFolder(string name)
    {
        var path = Path.Combine(folder, name);
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
    }

    public void Write<T>(string name, T value)
    {
        var path = Path.Combine(folder, name);
        var text = JsonSerializer.Serialize(value, Options);
        lock (_writing) // two requests can finish at the same moment and save the same file
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path + ".tmp", text);
            File.Move(path + ".tmp", path, overwrite: true);
        }
    }
}
