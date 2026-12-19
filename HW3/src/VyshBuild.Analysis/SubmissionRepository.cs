using VyshBuild.Shared;

namespace VyshBuild.Analysis;

public sealed class SubmissionRepository
{
    private readonly JsonDirectory<Submission> _records;
    private readonly object _gate = new object();

    public SubmissionRepository(string directory)
    {
        _records = new JsonDirectory<Submission>(directory);
    }

    public Submission Register(Guid id, RegisterSubmission request)
    {
        InputRules.Id(id);
        string student = InputRules.Text(request.Student, "Студент");
        string assignment = InputRules.Assignment(request.Assignment);
        string fileName = InputRules.FileName(request.FileName);
        string hash = InputRules.ValidateHash(request.Sha256);
        lock (_gate)
        {
            Submission? existing = _records.Get(id);
            if (existing is not null)
            {
                if (existing.Student != student || existing.Assignment != assignment
                    || existing.FileName != fileName || existing.Sha256 != hash)
                {
                    throw new ServiceException(409, "submission_conflict",
                        "Этот Id уже связан с другой сдачей. Для новой сдачи нужен новый Id.");
                }

                return existing;
            }
            Submission submission = new Submission(id, student, assignment, fileName,
                hash, DateTimeOffset.UtcNow, null);
            _records.Save(id, submission);
            return submission;
        }
    }

    public Submission Get(Guid id)
    {
        InputRules.Id(id);
        Submission? submission = _records.Get(id);
        if (submission is null)
        {
            throw new ServiceException(404, "submission_not_found", "Сдача не найдена.");
        }

        return submission;
    }

    public Submission Complete(Guid id, BuildReport report)
    {
        lock (_gate)
        {
            Submission current = Get(id);
            if (current.Report is not null)
            {
                return current;
            }

            if (report.SubmissionId != id)
            {
                throw new InvalidOperationException("Отчёт относится к другой сдаче.");
            }

            Submission updated = current with
            {
                Report = report
            };
            _records.Save(id, updated);
            return updated;
        }
    }

    public AssignmentSummary Summary(string assignment)
    {
        assignment = InputRules.Assignment(assignment);
        List<Submission> matching = new List<Submission>();
        int passed = 0;
        int failed = 0;
        int pending = 0;
        foreach (Submission submission in _records.GetAll())
        {
            if (submission.Assignment != assignment)
            {
                continue;
            }

            matching.Add(submission);
            if (submission.Report is null)
            {
                pending++;
            }
            else if (submission.Report.Success)
            {
                passed++;
            }
            else
            {
                failed++;
            }
        }
        matching.Sort(CompareSubmissions);
        return new AssignmentSummary(assignment, matching.Count, passed, failed, pending, matching.AsReadOnly());
    }

    private static int CompareSubmissions(Submission left, Submission right)
    {
        return left.SubmittedAt.CompareTo(right.SubmittedAt);
    }
}
