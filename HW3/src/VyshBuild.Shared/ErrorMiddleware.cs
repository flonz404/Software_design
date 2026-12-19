using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace VyshBuild.Shared;

public sealed class ErrorMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ErrorMiddleware> _logger;

    public ErrorMiddleware(RequestDelegate next, ILogger<ErrorMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            _logger.LogInformation("Клиент отключился: {TraceId}", context.TraceIdentifier);
        }
        catch (Exception exception)
        {
            if (context.Response.HasStarted)
            {
                throw;
            }

            int status = 500;
            string code = "internal_error";
            string message = "Внутренняя ошибка сервиса. Повторите запрос с тем же идентификатором.";
            if (exception is ServiceException known)
            {
                status = known.StatusCode;
                code = known.Code;
                message = known.Message;
            }
            else if (exception is BadHttpRequestException badRequest)
            {
                status = badRequest.StatusCode;
                code = "invalid_request";
                message = "Некорректный запрос или превышен допустимый размер загрузки.";
            }
            _logger.LogWarning(exception, "Запрос завершился ошибкой {Code}, {TraceId}", code, context.TraceIdentifier);
            context.Response.StatusCode = status;
            Guid? submissionId = context.Items["submissionId"] as Guid?;
            await context.Response.WriteAsJsonAsync(new ApiError(code, message,
                context.TraceIdentifier, submissionId));
        }
    }
}
