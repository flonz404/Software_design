using Microsoft.AspNetCore.Mvc;
using VyshBuild.Shared;

namespace VyshBuild.Analysis;

[ApiController]
[Route("submissions")]
public sealed class SubmissionsController : ControllerBase
{
    private readonly SubmissionRepository _repository;
    private readonly AnalysisService _service;

    public SubmissionsController(SubmissionRepository repository, AnalysisService service)
    {
        _repository = repository;
        _service = service;
    }

    [HttpPut("{id:guid}")]
    public ActionResult<Submission> Register(Guid id, RegisterSubmission request)
    {
        HttpContext.Items["submissionId"] = id;
        return Ok(_repository.Register(id, request));
    }

    [HttpPost("{id:guid}/analysis")]
    public async Task<ActionResult<Submission>> Analyze(Guid id, CancellationToken cancellationToken)
    {
        HttpContext.Items["submissionId"] = id;
        return Ok(await _service.AnalyzeAsync(id, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public ActionResult<Submission> Get(Guid id)
    {
        return Ok(_repository.Get(id));
    }

    [HttpGet("{id:guid}/report")]
    public ActionResult<BuildReport> Report(Guid id)
    {
        Submission submission = _repository.Get(id);
        if (submission.Report is null)
        {
            throw new ServiceException(409, "report_pending", "Отчёт ещё не сформирован. Повторите загрузку или анализ с тем же Id.");
        }

        return Ok(submission.Report);
    }

    [HttpGet("/assignments/{assignment}/reports")]
    public ActionResult<AssignmentSummary> Summary(string assignment)
    {
        return Ok(_repository.Summary(assignment));
    }
}
