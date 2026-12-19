namespace VyshBuild.Shared;

public sealed record RegisterSubmission(string Student, string Assignment, string FileName, string Sha256);
public sealed record Artifact(Guid Id, string FileName, long Size, string Sha256, DateTimeOffset CreatedAt);
public sealed record CheckResult(string Code, bool Passed, string Message);
public sealed record BuildReport(Guid SubmissionId, string RuleVersion, bool Success,
    DateTimeOffset CheckedAt, IReadOnlyList<CheckResult> Checks);
public sealed record Submission(Guid Id, string Student, string Assignment, string FileName,
    string Sha256, DateTimeOffset SubmittedAt, BuildReport? Report)
{
    public string Status
    {
        get
        {
            if (Report is null)
            {
                return "Pending";
            }

            if (Report.Success)
            {
                return "Passed";
            }

            return "Failed";
        }
    }
}
public sealed record AssignmentSummary(string Assignment, int Total, int Passed, int Failed,
    int Pending, IReadOnlyList<Submission> Submissions);
public sealed record ApiError(string Code, string Message, string TraceId, Guid? SubmissionId);
