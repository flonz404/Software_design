using System.Security.Cryptography;

namespace VyshBuild.Shared;

public static class InputRules
{
    public const int MaxUploadBytes = 10 * 1024 * 1024;
    public const int MaxRequestBytes = MaxUploadBytes + 64 * 1024;

    public static string Text(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 120)
        {
            throw new ServiceException(400, "invalid_input", $"{field}: от 1 до 120 символов.");
        }

        return value.Trim();
    }

    public static string FileName(string? name)
    {
        string result = Path.GetFileName((name ?? "").Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(result) || result.Length > 200
            || !result.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new ServiceException(400, "invalid_filename", "Загрузите файл с расширением .zip (до 200 символов в имени).");
        }

        return result;
    }

    public static string Assignment(string? value)
    {
        string assignment = Text(value, "Задание");
        if (assignment == "." || assignment == "..")
        {
            throw new ServiceException(400, "invalid_assignment", "Укажите название задания.");
        }

        foreach (char character in assignment)
        {
            if (!char.IsLetterOrDigit(character) && character != ' ' && character != '-'
                && character != '_' && character != '.')
            {
                throw new ServiceException(400, "invalid_assignment",
                    "Задание: допустимы буквы, цифры, пробелы, дефис, точка и подчёркивание.");
            }
        }
        return assignment;
    }

    public static void Id(Guid id)
    {
        if (id == Guid.Empty)
        {
            throw new ServiceException(400, "invalid_id", "Идентификатор не должен быть пустым UUID.");
        }
    }

    public static string Hash(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    public static string ValidateHash(string? hash)
    {
        if (hash is null || hash.Length != 64)
        {
            throw new ServiceException(400, "invalid_hash", "Ожидается SHA-256 из 64 шестнадцатеричных символов.");
        }

        foreach (char character in hash)
        {
            if (!Uri.IsHexDigit(character))
            {
                throw new ServiceException(400, "invalid_hash", "Некорректный SHA-256.");
            }
        }
        return hash.ToLowerInvariant();
    }

    public static async Task<byte[]> ReadUploadAsync(Stream stream, CancellationToken cancellationToken)
    {
        using MemoryStream result = new MemoryStream();
        byte[] buffer = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (result.Length + count > MaxUploadBytes)
            {
                throw new ServiceException(413, "file_too_large", "Максимальный размер файла: 10 МиБ.");
            }

            await result.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
        }
        if (result.Length == 0)
        {
            throw new ServiceException(400, "empty_file", "Файл пуст.");
        }

        return result.ToArray();
    }
}
