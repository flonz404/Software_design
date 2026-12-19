using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using VyshBuild.Shared;

namespace VyshBuild.Gateway;

[ApiController]
public sealed class SubmissionsController : ControllerBase
{
    private readonly SubmissionWorkflow _workflow;
    private readonly RemoteService _remote;

    public SubmissionsController(SubmissionWorkflow workflow, RemoteService remote)
    {
        _workflow = workflow;
        _remote = remote;
    }

    [HttpPost("/submissions")]
    [RequestSizeLimit(InputRules.MaxRequestBytes)]
    public async Task<ActionResult<Submission>> Submit([FromForm] string student,
        [FromForm] string assignment, IFormFile file, CancellationToken cancellationToken)
    {
        Guid id = Guid.NewGuid();
        if (Request.Headers.TryGetValue("Idempotency-Key", out StringValues key))
        {
            if (!Guid.TryParse(key.ToString(), out id))
            {
                throw new ServiceException(400, "invalid_key", "Idempotency-Key должен быть UUID.");
            }
        }
        InputRules.Id(id);
        HttpContext.Items["submissionId"] = id;
        student = InputRules.Text(student, "Студент");
        assignment = InputRules.Assignment(assignment);
        string name = InputRules.FileName(file.FileName);
        using Stream stream = file.OpenReadStream();
        byte[] bytes = await InputRules.ReadUploadAsync(stream, cancellationToken);
        Submission result = await _workflow.SubmitAsync(id, student, assignment, name, bytes, cancellationToken);
        return Ok(result);
    }

    [HttpGet("/submissions/{id:guid}")]
    public async Task<ActionResult<Submission>> Get(Guid id, CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, $"submissions/{id}");
        Submission submission = await _remote.JsonAsync<Submission>("Analysis", request, cancellationToken);
        return Ok(submission);
    }

    [HttpGet("/submissions/{id:guid}/report")]
    public async Task<ActionResult<BuildReport>> Report(Guid id, CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, $"submissions/{id}/report");
        BuildReport report = await _remote.JsonAsync<BuildReport>("Analysis", request, cancellationToken);
        return Ok(report);
    }

    [HttpPost("/submissions/{id:guid}/analysis")]
    public async Task<ActionResult<Submission>> Analyze(Guid id, CancellationToken cancellationToken)
    {
        HttpContext.Items["submissionId"] = id;
        Submission submission = await _workflow.AnalyzeAsync(id, cancellationToken);
        return Ok(submission);
    }

    [HttpGet("/assignments/{assignment}/reports")]
    public async Task<ActionResult<AssignmentSummary>> Summary(string assignment, CancellationToken cancellationToken)
    {
        assignment = InputRules.Assignment(assignment);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get,
            $"assignments/{Uri.EscapeDataString(assignment)}/reports");
        AssignmentSummary summary = await _remote.JsonAsync<AssignmentSummary>("Analysis", request, cancellationToken);
        return Ok(summary);
    }

    [HttpGet("/artifacts/{id:guid}")]
    public async Task<ActionResult<Artifact>> Artifact(Guid id, CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, $"artifacts/{id}");
        Artifact artifact = await _remote.JsonAsync<Artifact>("Store", request, cancellationToken);
        return Ok(artifact);
    }

    [HttpGet("/artifacts/{id:guid}/content")]
    public async Task<IActionResult> Download(Guid id, CancellationToken cancellationToken)
    {
        InputRules.Id(id);
        using HttpRequestMessage metadata = new HttpRequestMessage(HttpMethod.Get, $"artifacts/{id}");
        Artifact artifact = await _remote.JsonAsync<Artifact>("Store", metadata, cancellationToken);
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, $"artifacts/{id}/content");
        using HttpResponseMessage response = await _remote.SendAsync("Store", request, cancellationToken);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return File(bytes, "application/zip", artifact.FileName);
    }
}
