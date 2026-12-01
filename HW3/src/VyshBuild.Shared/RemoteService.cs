using System.Net.Http.Json;
using System.Text.Json;

namespace VyshBuild.Shared;

public sealed class RemoteService
{
    private readonly IHttpClientFactory _factory;

    public RemoteService(IHttpClientFactory factory)
    {
        _factory = factory;
    }

    public async Task<HttpResponseMessage> SendAsync(string service, HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            using HttpClient client = _factory.CreateClient(service);
            response = await client.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ServiceException(504, "upstream_timeout",
                $"Сервис {service} не ответил вовремя. Результат операции неизвестен; проверьте сдачу по её Id.");
        }
        catch (HttpRequestException)
        {
            throw new ServiceException(503, "upstream_unavailable",
                $"Сервис {service} недоступен. Повторите запрос с тем же идентификатором.");
        }
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            ApiError? error = null;
            try
            {
                error = await response.Content.ReadFromJsonAsync<ApiError>(cancellationToken);
            }
            catch (JsonException)
            {
            }
            catch (NotSupportedException)
            {
            }
            int status = (int)response.StatusCode;
            if (status >= 500 && status != 503 && status != 504)
            {
                status = 502;
            }

            throw new ServiceException(status, error?.Code ?? "upstream_error",
                error?.Message ?? $"Сервис {service} вернул ошибку.");
        }
    }

    public async Task<T> JsonAsync<T>(string service, HttpRequestMessage request,
        CancellationToken cancellationToken) where T : class
    {
        using HttpResponseMessage response = await SendAsync(service, request, cancellationToken);
        try
        {
            T? result = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
            if (result is null)
            {
                throw new ServiceException(502, "invalid_response", $"Сервис {service} вернул пустой ответ.");
            }

            return result;
        }
        catch (JsonException)
        {
            throw new ServiceException(502, "invalid_response", $"Некорректный ответ сервиса {service}.");
        }
    }
}
