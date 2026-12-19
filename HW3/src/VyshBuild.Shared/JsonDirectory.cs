using System.Text.Json;

namespace VyshBuild.Shared;

public sealed class JsonDirectory<T> where T : class
{
    private readonly string _directory;
    private readonly JsonSerializerOptions _options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    public JsonDirectory(string directory)
    {
        _directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(_directory);
    }

    public T? Get(Guid id)
    {
        string path = Path.Combine(_directory, id.ToString("D") + ".json");
        if (!File.Exists(path))
        {
            return null;
        }

        string json = File.ReadAllText(path);
        T? item = JsonSerializer.Deserialize<T>(json, _options);
        if (item is null)
        {
            throw new InvalidDataException("Пустая запись в хранилище.");
        }

        return item;
    }

    public IReadOnlyList<T> GetAll()
    {
        List<T> result = new List<T>();
        foreach (string path in Directory.GetFiles(_directory, "*.json"))
        {
            if (Guid.TryParse(Path.GetFileNameWithoutExtension(path), out Guid id))
            {
                T? item = Get(id);
                if (item is not null)
                {
                    result.Add(item);
                }
            }
        }
        return result.AsReadOnly();
    }

    public void Save(Guid id, T item)
    {
        string path = Path.Combine(_directory, id.ToString("D") + ".json");
        string temporary = Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(item, _options));
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }
}
