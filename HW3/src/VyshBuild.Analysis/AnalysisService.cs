using VyshBuild.Shared;

namespace VyshBuild.Analysis;

public sealed class AnalysisService
{
    private readonly SubmissionRepository _repository;
    private readonly ZipAnalyzer _analyzer;
    private readonly RemoteService _remote;
    private readonly SemaphoreSlim _analysisGate = new SemaphoreSlim(1, 1);

    public AnalysisService(SubmissionRepository repository, ZipAnalyzer analyzer, RemoteService remote)
    {
        _repository = repository;
        _analyzer = analyzer;
        _remote = remote;
    }

    public async Task<Submission> AnalyzeAsync(Guid id, CancellationToken cancellationToken)
    {
        Submission submission = _repository.Get(id);
        if (submission.Report is not null)
        {
            return submission;
        }

        if (!await _analysisGate.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken))
        {
            throw new ServiceException(503, "analyzer_busy", "Анализатор занят. Повторите запрос с тем же Id.");
        }

        try
        {
            submission = _repository.Get(id);
            if (submission.Report is not null)
            {
                return submission;
            }

            using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, $"artifacts/{id}/content");
            using HttpResponseMessage response = await _remote.SendAsync("Store", request, cancellationToken);
            await using Stream stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            byte[] bytes = await InputRules.ReadUploadAsync(stream, cancellationToken);
            if (InputRules.Hash(bytes) != submission.Sha256)
            {
                throw new ServiceException(409, "hash_mismatch", "Содержимое файла не соответствует зарегистрированной сдаче.");
            }

            BuildReport report = _analyzer.Analyze(id, bytes, cancellationToken);
            return _repository.Complete(id, report);
        }
        finally
        {
            _analysisGate.Release();
        }
    }
}
