using System.IO.Compression;
using System.Text;
using VyshBuild.Analysis;
using VyshBuild.Shared;
using Xunit;

namespace VyshBuild.Tests;

public sealed class ZipAnalyzerTests
{
    private const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>";

    [Fact]
    public void ValidProjectInsideDirectoryPasses()
    {
        byte[] zip = Zip(("src/App/App.csproj", Project), ("src/App/Program.cs", "Console.WriteLine(1);"));
        Guid id = Guid.NewGuid();
        BuildReport report = new ZipAnalyzer().Analyze(id, zip);
        Assert.True(report.Success);
        Assert.Equal(id, report.SubmissionId);
        Assert.Equal(ZipAnalyzer.RuleVersion, report.RuleVersion);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\uFEFF")]
    public void Utf8ProjectWithOrWithoutBomPasses(string prefix)
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(),
            Zip(("App.csproj", prefix + Project), ("App.cs", "class App {}")));
        Assert.True(report.Success);
    }

    [Theory]
    [InlineData("README.md", "Только описание")]
    [InlineData("App.csproj", Project)]
    [InlineData("Program.cs", "Console.WriteLine(1);")]
    [InlineData("obj/App.csproj", Project)]
    public void IncompleteProjectFails(string name, string content)
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip((name, content)));
        Assert.False(report.Success);
    }

    [Theory]
    [InlineData("../escape.cs")]
    [InlineData("/absolute.cs")]
    [InlineData("C:/file.cs")]
    [InlineData("src/../file.cs")]
    [InlineData("..\\file.cs")]
    public void UnsafePathsFail(string path)
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip((path, "data")));
        Assert.False(report.Success);
        Assert.Equal("archive_paths", report.Checks[0].Code);
    }

    [Theory]
    [InlineData("<Project>")]
    [InlineData("<Project />")]
    [InlineData("<Other><TargetFramework>net10.0</TargetFramework></Other>")]
    [InlineData("<!DOCTYPE Project [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><Project>&x;</Project>")]
    public void InvalidProjectXmlFails(string xml)
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip(("App.csproj", xml), ("App.cs", "class App {}")));
        Assert.False(report.Success);
        AssertFailedCheck(report, "project_xml");
    }

    [Fact]
    public void UnrelatedOrGeneratedSourcesDoNotPass()
    {
        byte[] zip = Zip(("App/App.csproj", Project), ("Other/Class.cs", "class A {}"), ("App/obj/Class.cs", "class A {}"));
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), zip);
        Assert.False(report.Success);
        AssertFailedCheck(report, "project_sources");
    }

    [Fact]
    public void EmptySourceDoesNotPass()
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip(("App.csproj", Project), ("App.cs", "  \n")));
        Assert.False(report.Success);
        AssertFailedCheck(report, "sources");
    }

    [Fact]
    public void DuplicatePathsFail()
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip(("App.cs", "a"), ("app.cs", "b")));
        Assert.Equal("archive_paths", report.Checks[0].Code);
        Assert.False(report.Success);
    }

    [Fact]
    public void CorruptZipProducesFailedReport()
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Encoding.UTF8.GetBytes("not a zip"));
        Assert.False(report.Success);
        Assert.Equal("invalid_zip", report.Checks[0].Code);
    }

    [Fact]
    public void EmptyZipFails()
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip());
        Assert.False(report.Success);
        Assert.Equal("archive_size", report.Checks[0].Code);
    }

    [Fact]
    public void TooManyEntriesFail()
    {
        List<(string, string)> entries = new List<(string, string)>();
        for (int i = 0; i <= ZipAnalyzer.MaxEntries; i++)
        {
            entries.Add(($"{i}.txt", "a"));
        }

        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip(entries.ToArray()));
        Assert.False(report.Success);
        Assert.Equal("archive_size", report.Checks[0].Code);
    }

    [Fact]
    public void ExpandedEntryLimitIsEnforced()
    {
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(),
            Zip(("huge.txt", new string('a', (int)ZipAnalyzer.MaxEntryBytes + 1))));
        Assert.False(report.Success);
        Assert.Equal("expanded_size", report.Checks[0].Code);
    }

    [Fact]
    public void ExpandedArchiveLimitIsEnforced()
    {
        List<(string, string)> entries = new List<(string, string)>();
        string content = new string('a', (int)ZipAnalyzer.MaxEntryBytes);
        for (int i = 0; i < 11; i++)
        {
            entries.Add(($"{i}.txt", content));
        }

        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), Zip(entries.ToArray()));
        Assert.False(report.Success);
        Assert.Equal("expanded_size", report.Checks[0].Code);
    }

    [Fact]
    public void SymbolicLinkFails()
    {
        using MemoryStream stream = new MemoryStream();
        using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            ZipArchiveEntry entry = archive.CreateEntry("link.cs");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using StreamWriter writer = new StreamWriter(entry.Open());
            writer.Write("target.cs");
        }
        BuildReport report = new ZipAnalyzer().Analyze(Guid.NewGuid(), stream.ToArray());
        Assert.False(report.Success);
        Assert.Equal("archive_paths", report.Checks[0].Code);
    }

    internal static byte[] Zip(params (string Name, string Content)[] entries)
    {
        using MemoryStream stream = new MemoryStream();
        using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach ((string name, string content) in entries)
            {
                using StreamWriter writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }
        return stream.ToArray();
    }

    private static void AssertFailedCheck(BuildReport report, string code)
    {
        foreach (CheckResult check in report.Checks)
        {
            if (check.Code == code && !check.Passed)
            {
                return;
            }
        }

        Assert.Fail($"Expected failed check {code}");
    }
}
