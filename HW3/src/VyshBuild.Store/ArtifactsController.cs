using Microsoft.AspNetCore.Mvc;
using VyshBuild.Shared;

namespace VyshBuild.Store;

[ApiController]
[Route("artifacts")]
public sealed class ArtifactsController : ControllerBase
{
    private readonly ArtifactStore _store;

    public ArtifactsController(ArtifactStore store)
    {
        _store = store;
    }

    [HttpPut("{id:guid}")]
    [RequestSizeLimit(InputRules.MaxRequestBytes)]
    public async Task<ActionResult<Artifact>> Save(Guid id, IFormFile file, CancellationToken cancellationToken)
    {
        string name = InputRules.FileName(file.FileName);
        await using Stream stream = file.OpenReadStream();
        byte[] bytes = await InputRules.ReadUploadAsync(stream, cancellationToken);
        Artifact artifact = await _store.SaveAsync(id, name, bytes, cancellationToken);
        return Ok(artifact);
    }

    [HttpGet("{id:guid}")]
    public ActionResult<Artifact> Get(Guid id)
    {
        return Ok(_store.Get(id));
    }

    [HttpGet("{id:guid}/content")]
    public IActionResult Content(Guid id)
    {
        Artifact artifact = _store.Get(id);
        return PhysicalFile(_store.ContentPath(id), "application/zip", artifact.FileName);
    }
}
