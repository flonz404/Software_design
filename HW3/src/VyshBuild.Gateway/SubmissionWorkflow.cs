using VyshBuild.Shared;

namespace VyshBuild.Gateway;

public sealed class SubmissionWorkflow
{
    private readonly RemoteService _remote;

    public SubmissionWorkflow(RemoteService remote)
    {
        _remote = remote;
    }

    public async Task<Submission> SubmitAsync(Guid id, string student, string assignment,
        string fileName, byte[] bytes, CancellationToken cancellationToken)
    {
        RegisterSubmission registration = new RegisterSubmission(
            InputRules.Text(student, "Студент"), InputRules.Assignment(assignment),
            InputRules.FileName(fileName), InputRules.Hash(bytes));
        using HttpRequestMessage register = new HttpRequestMessage(HttpMethod.Put, $"submissions/{id}");
        register.Content = JsonContent.Create(registration);
        Submission submission = await _remote.JsonAsync<Submission>("Analysis", register, cancellationToken);
        if (submission.Report is not null)
        {
            return submission;
        }

        using HttpRequestMessage store = new HttpRequestMessage(HttpMethod.Put, $"artifacts/{id}");
        MultipartFormDataContent form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", registration.FileName);
        store.Content = form;
        using HttpResponseMessage stored = await _remote.SendAsync("Store", store, cancellationToken);
        return await AnalyzeAsync(id, cancellationToken);
    }

    public async Task<Submission> AnalyzeAsync(Guid id, CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        using HttpRequestMessage analyze = new HttpRequestMessage(HttpMethod.Post, $"submissions/{id}/analysis");
        return await _remote.JsonAsync<Submission>("Analysis", analyze, cancellationToken);
    }
}
