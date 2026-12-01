using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using VyshBuild.Shared;

namespace VyshBuild.Analysis;

public sealed class ZipAnalyzer
{
    public const string RuleVersion = "csharp-structure-v1";
    public const int MaxEntries = 500;
    public const long MaxExpandedBytes = 50 * 1024 * 1024;
    public const long MaxEntryBytes = 5 * 1024 * 1024;

    public BuildReport Analyze(Guid submissionId, byte[] bytes, CancellationToken cancellationToken = default)
    {
        List<CheckResult> checks = new List<CheckResult>();
        try
        {
            using MemoryStream stream = new MemoryStream(bytes, false);
            using ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count == 0 || archive.Entries.Count > MaxEntries)
            {
                return Failed(submissionId, "archive_size", "В архиве должно быть от 1 до 500 записей.");
            }

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> projects = new Dictionary<string, string>();
            List<string> sources = new List<string>();
            long total = 0;
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string path = entry.FullName.Replace('\\', '/');
                if (!SafePath(path) || !names.Add(path.TrimEnd('/')))
                {
                    return Failed(submissionId, "archive_paths", "Небезопасный или повторяющийся путь в ZIP.");
                }

                int kind = (entry.ExternalAttributes >> 16) & 0xF000;
                if (kind == 0xA000)
                {
                    return Failed(submissionId, "archive_paths", "Символические ссылки в ZIP не поддерживаются.");
                }

                if (entry.Length > MaxEntryBytes || entry.Length > MaxExpandedBytes - total)
                {
                    return Failed(submissionId, "expanded_size", "Превышен лимит распакованных данных: 5 МиБ на запись, 50 МиБ на архив.");
                }

                using Stream content = entry.Open();
                using MemoryStream expanded = new MemoryStream();
                byte[] buffer = new byte[81920];
                int count;
                while ((count = content.Read(buffer)) > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    total += count;
                    if (expanded.Length + count > MaxEntryBytes || total > MaxExpandedBytes)
                    {
                        return Failed(submissionId, "expanded_size", "Превышен лимит распакованных данных.");
                    }

                    expanded.Write(buffer, 0, count);
                }
                if (IgnoredPath(path))
                {
                    continue;
                }

                if (path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                {
                    projects.Add(path, Encoding.UTF8.GetString(expanded.ToArray()));
                }

                if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(expanded.ToArray())))
                {
                    sources.Add(path);
                }
            }

            checks.Add(new CheckResult("archive", true, "ZIP прочитан в памяти, пути и размеры проверены."));
            checks.Add(new CheckResult("projects", projects.Count > 0, $"Найдено .csproj: {projects.Count}."));
            checks.Add(new CheckResult("sources", sources.Count > 0, $"Найдено непустых .cs: {sources.Count}."));
            AddProjectChecks(projects, sources, checks);

            bool success = true;
            foreach (CheckResult check in checks)
            {
                if (!check.Passed)
                {
                    success = false;
                    break;
                }
            }
            return new BuildReport(submissionId, RuleVersion, success, DateTimeOffset.UtcNow, checks.AsReadOnly());
        }
        catch (InvalidDataException)
        {
            return Failed(submissionId, "invalid_zip", "Файл не является читаемым ZIP-архивом.");
        }
        catch (IOException)
        {
            return Failed(submissionId, "invalid_zip", "Не удалось прочитать содержимое ZIP-архива.");
        }
    }

    private static void AddProjectChecks(Dictionary<string, string> projects,
        List<string> sources, List<CheckResult> checks)
    {
        foreach (KeyValuePair<string, string> project in projects)
        {
            string path = project.Key;
            bool valid = ValidProject(project.Value);
            string message;
            if (valid)
            {
                message = $"{path}: корректный Project и указан TargetFramework/TargetFrameworks.";
            }
            else
            {
                message = $"{path}: ожидается XML Project с явным TargetFramework/TargetFrameworks, без DTD.";
            }
            checks.Add(new CheckResult("project_xml", valid, message));

            bool hasSources = HasSources(path, sources);
            if (hasSources)
            {
                message = $"{path}: исходники внутри каталога проекта найдены.";
            }
            else
            {
                message = $"{path}: исходники внутри каталога проекта не найдены.";
            }
            checks.Add(new CheckResult("project_sources", hasSources, message));
        }
    }

    private static bool HasSources(string projectPath, List<string> sources)
    {
        string directory = "";
        int slash = projectPath.LastIndexOf('/');
        if (slash >= 0)
        {
            directory = projectPath.Substring(0, slash + 1);
        }

        foreach (string source in sources)
        {
            if (source.StartsWith(directory, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool SafePath(string path)
    {
        if (string.IsNullOrEmpty(path) || path.StartsWith('/') || path.Contains(':') || path.Contains('\0'))
        {
            return false;
        }

        foreach (string segment in path.Split('/'))
        {
            if (segment == ".." || segment == ".")
            {
                return false;
            }
        }

        return true;
    }

    private static bool IgnoredPath(string path)
    {
        foreach (string segment in path.Split('/'))
        {
            if (segment.Equals("bin", StringComparison.OrdinalIgnoreCase)
                || segment.Equals("obj", StringComparison.OrdinalIgnoreCase)
                || segment.Equals(".git", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ValidProject(string xml)
    {
        try
        {
            using StringReader input = new StringReader(xml.TrimStart('\uFEFF'));
            XmlReaderSettings settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            using XmlReader reader = XmlReader.Create(input, settings);
            XDocument document = XDocument.Load(reader);
            if (document.Root?.Name.LocalName != "Project")
            {
                return false;
            }

            foreach (XElement element in document.Root.Descendants())
            {
                if ((element.Name.LocalName == "TargetFramework" || element.Name.LocalName == "TargetFrameworks")
                    && !string.IsNullOrWhiteSpace(element.Value))
                {
                    return true;
                }
            }
            return false;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    private static BuildReport Failed(Guid id, string code, string message)
    {
        return new BuildReport(id, RuleVersion, false, DateTimeOffset.UtcNow,
            new[] { new CheckResult(code, false, message) });
    }
}
