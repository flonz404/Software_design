using VyshBuild.Analysis;
using VyshBuild.Shared;
using VyshBuild.Store;
using Xunit;

namespace VyshBuild.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "vyshbuild-tests-" + Guid.NewGuid());
    private static readonly RegisterSubmission Registration = new RegisterSubmission("Иван", "HW3", "work.zip", new string('a', 64));

    [Fact]
    public void RegistrationIsIdempotentAndSurvivesNewRepository()
    {
        Guid id = Guid.NewGuid();
        SubmissionRepository repository = new SubmissionRepository(_directory);
        Submission original = repository.Register(id, Registration);
        Submission repeated = repository.Register(id, Registration);
        Submission restored = new SubmissionRepository(_directory).Get(id);
        Assert.Equal(original, repeated);
        Assert.Equal(original, restored);
        Assert.Equal("Pending", restored.Status);
        Assert.Single(repository.Summary("HW3").Submissions);
    }

    [Theory]
    [InlineData("student")]
    [InlineData("assignment")]
    [InlineData("hash")]
    [InlineData("filename")]
    public void SameIdWithChangedDataConflicts(string field)
    {
        Guid id = Guid.NewGuid();
        SubmissionRepository repository = new SubmissionRepository(_directory);
        repository.Register(id, Registration);
        RegisterSubmission changed;
        if (field == "student")
        {
            changed = Registration with
            {
                Student = "Другой"
            };
        }
        else if (field == "assignment")
        {
            changed = Registration with
            {
                Assignment = "HW4"
            };
        }
        else if (field == "hash")
        {
            changed = Registration with
            {
                Sha256 = new string('b', 64)
            };
        }
        else
        {
            changed = Registration with
            {
                FileName = "other.zip"
            };
        }
        void Act()
        {
            repository.Register(id, changed);
        }
        ServiceException error = Assert.Throws<ServiceException>(Act);
        Assert.Equal(409, error.StatusCode);
        Assert.Equal("Иван", repository.Get(id).Student);
    }

    [Fact]
    public void SummarySeparatesPendingFailedPassedAndAssignments()
    {
        SubmissionRepository repository = new SubmissionRepository(_directory);
        Guid passed = Guid.NewGuid();
        Guid failed = Guid.NewGuid();
        repository.Register(passed, Registration);
        repository.Register(failed, Registration);
        repository.Register(Guid.NewGuid(), Registration);
        repository.Register(Guid.NewGuid(), Registration with
        {
            Assignment = "HW4"
        });
        repository.Complete(passed, Report(passed, true));
        repository.Complete(failed, Report(failed, false));
        AssignmentSummary summary = new SubmissionRepository(_directory).Summary("HW3");
        Assert.Equal(3, summary.Total);
        Assert.Equal(1, summary.Passed);
        Assert.Equal(1, summary.Failed);
        Assert.Equal(1, summary.Pending);
    }

    [Fact]
    public void CompletedReportCannotBeOverwritten()
    {
        SubmissionRepository repository = new SubmissionRepository(_directory);
        Guid id = Guid.NewGuid();
        repository.Register(id, Registration);
        Submission first = repository.Complete(id, Report(id, true));
        Submission repeated = repository.Complete(id, Report(id, false));
        Assert.NotNull(first.Report);
        Assert.NotNull(repeated.Report);
        Assert.Equal(first.Report.SubmissionId, repeated.Report.SubmissionId);
        Assert.Equal(first.Report.CheckedAt, repeated.Report.CheckedAt);
        Assert.Equal(first.Report.Success, repeated.Report.Success);
        Assert.Equal(first.Report.Checks, repeated.Report.Checks);
        Assert.Equal("Passed", repeated.Status);
    }

    [Fact]
    public void ReportForAnotherSubmissionIsRejected()
    {
        SubmissionRepository repository = new SubmissionRepository(_directory);
        Guid id = Guid.NewGuid();
        repository.Register(id, Registration);
        void Act()
        {
            repository.Complete(id, Report(Guid.NewGuid(), true));
        }
        Assert.Throws<InvalidOperationException>(Act);
        Assert.Null(repository.Get(id).Report);
    }

    [Fact]
    public async Task ArtifactIsDurableAndIdempotent()
    {
        ArtifactStore store = new ArtifactStore(_directory);
        Guid id = Guid.NewGuid();
        byte[] bytes = { 1, 2, 3 };
        Artifact first = await store.SaveAsync(id, "work.zip", bytes, default);
        Artifact repeated = await store.SaveAsync(id, "work.zip", bytes, default);
        ArtifactStore restored = new ArtifactStore(_directory);
        Assert.Equal(first, repeated);
        Assert.Equal(first, restored.Get(id));
        Assert.Equal(bytes, await File.ReadAllBytesAsync(restored.ContentPath(id)));
    }

    [Fact]
    public async Task ConflictingUploadKeepsOriginalBytes()
    {
        ArtifactStore store = new ArtifactStore(_directory);
        Guid id = Guid.NewGuid();
        byte[] original = { 1, 2, 3 };
        await store.SaveAsync(id, "work.zip", original, default);
        async Task Act()
        {
            await store.SaveAsync(id, "work.zip", new byte[] { 4 }, default);
        }
        ServiceException error = await Assert.ThrowsAsync<ServiceException>(Act);
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(original, await File.ReadAllBytesAsync(store.ContentPath(id)));
    }

    private static BuildReport Report(Guid id, bool success)
    {
        return new BuildReport(id, "test", success, DateTimeOffset.UtcNow, Array.Empty<CheckResult>());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }
}
