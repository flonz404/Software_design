using System.Text.Json;
using VyshBuild.Shared;

namespace VyshBuild.Store;

public sealed class ArtifactStore
{
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

    public ArtifactStore(string directory)
    {
        _directory = Path.GetFullPath(directory);
        Directory.CreateDirectory(_directory);
    }

    public async Task<Artifact> SaveAsync(Guid id, string name, byte[] bytes,
        CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        name = InputRules.FileName(name);
        if (bytes.Length == 0 || bytes.Length > InputRules.MaxUploadBytes)
        {
            throw new ServiceException(400, "invalid_size", "Размер файла должен быть от 1 байта до 10 МиБ.");
        }

        string hash = InputRules.Hash(bytes);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            string destination = Path.Combine(_directory, id.ToString("D"));
            if (Directory.Exists(destination))
            {
                Artifact existing = Get(id);
                if (existing.Sha256 != hash || existing.FileName != name)
                {
                    throw new ServiceException(409, "artifact_conflict", "Этот Id уже связан с другим файлом.");
                }

                return existing;
            }
            Artifact artifact = new Artifact(id, name, bytes.Length, hash, DateTimeOffset.UtcNow);
            string temporary = Path.Combine(_directory, ".upload-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            try
            {
                await File.WriteAllBytesAsync(Path.Combine(temporary, "content.bin"), bytes, cancellationToken);
                await File.WriteAllTextAsync(Path.Combine(temporary, "metadata.json"),
                    JsonSerializer.Serialize(artifact), cancellationToken);
                Directory.Move(temporary, destination);
            }
            finally
            {
                if (Directory.Exists(temporary))
                {
                    Directory.Delete(temporary, true);
                }
            }
            return artifact;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Artifact Get(Guid id)
    {
        InputRules.Id(id);
        string path = Path.Combine(_directory, id.ToString("D"), "metadata.json");
        if (!File.Exists(path))
        {
            throw new ServiceException(404, "artifact_not_found", "Файл не найден. Повторите загрузку с тем же Id.");
        }

        string json = File.ReadAllText(path);
        Artifact? artifact = JsonSerializer.Deserialize<Artifact>(json);
        if (artifact is null)
        {
            throw new InvalidDataException("Некорректные метаданные файла.");
        }

        return artifact;
    }

    public string ContentPath(Guid id)
    {
        Get(id);
        return Path.Combine(_directory, id.ToString("D"), "content.bin");
    }
}
