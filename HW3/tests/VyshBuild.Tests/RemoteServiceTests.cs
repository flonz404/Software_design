using System.Net;
using System.Net.Http.Json;
using VyshBuild.Shared;
using Xunit;

namespace VyshBuild.Tests;

public sealed class RemoteServiceTests
{
    [Theory]
    [InlineData("offline", 503)]
    [InlineData("timeout", 504)]
    [InlineData("crash", 502)]
    [InlineData("conflict", 409)]
    public async Task UpstreamFailureMapsToMeaningfulStatus(string mode, int expectedStatus)
    {
        RemoteService remote = new RemoteService(new ClientFactory(mode));
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "test");
        async Task Act()
        {
            using HttpResponseMessage response = await remote.SendAsync("Store", request, default);
        }
        ServiceException exception = await Assert.ThrowsAsync<ServiceException>(Act);
        Assert.Equal(expectedStatus, exception.StatusCode);
        Assert.NotEmpty(exception.Message);
    }

    [Fact]
    public async Task CallerCancellationIsNotUpstreamTimeout()
    {
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        RemoteService remote = new RemoteService(new ClientFactory("timeout"));
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, "test");
        async Task Act()
        {
            using HttpResponseMessage response = await remote.SendAsync("Store", request, cancellation.Token);
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(Act);
    }

    private sealed class ClientFactory : IHttpClientFactory
    {
        private readonly string _mode;
        public ClientFactory(string mode)
        {
            _mode = mode;
        }
        public HttpClient CreateClient(string name)
        {
            return new HttpClient(new Handler(_mode)) { BaseAddress = new Uri("http://test/") };
        }
    }

    private sealed class Handler : HttpMessageHandler
    {
        private readonly string _mode;
        public Handler(string mode)
        {
            _mode = mode;
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_mode == "offline")
            {
                throw new HttpRequestException("Offline");
            }

            if (_mode == "timeout")
            {
                throw new TaskCanceledException("Timeout");
            }

            HttpStatusCode status = HttpStatusCode.Conflict;
            if (_mode == "crash")
            {
                status = HttpStatusCode.InternalServerError;
            }
            HttpResponseMessage response = new HttpResponseMessage(status);
            response.Content = JsonContent.Create(new ApiError("test_error", "Test error", "trace", null));
            return Task.FromResult(response);
        }
    }
}
