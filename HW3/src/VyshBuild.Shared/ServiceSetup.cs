using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Net;

namespace VyshBuild.Shared;

public static class ServiceSetup
{
    public static void Configure(WebApplicationBuilder builder)
    {
        builder.Services.AddControllers().ConfigureApiBehaviorOptions(ConfigureValidation);
        builder.Services.Configure<FormOptions>(ConfigureForms);
        builder.Services.AddHealthChecks();
    }

    private static void ConfigureForms(FormOptions options)
    {
        options.MultipartBodyLengthLimit = InputRules.MaxRequestBytes;
    }

    private static void ConfigureValidation(ApiBehaviorOptions options)
    {
        options.InvalidModelStateResponseFactory = ValidationError;
    }

    private static IActionResult ValidationError(ActionContext context)
    {
        return new BadRequestObjectResult(new ApiError("invalid_request",
            "Проверьте обязательные поля, формат UUID и тип тела запроса.",
            context.HttpContext.TraceIdentifier, null));
    }

    public static async Task<bool> IsHealthProbeAsync(string[] args)
    {
        if (args.Length != 1 || args[0] != "--healthcheck")
        {
            return false;
        }

        using HttpClient client = new HttpClient();
        client.Timeout = TimeSpan.FromSeconds(2);
        try
        {
            using HttpResponseMessage response = await client.GetAsync("http://127.0.0.1:8080/health");
            if (response.StatusCode == HttpStatusCode.OK)
            {
                Environment.ExitCode = 0;
            }
            else
            {
                Environment.ExitCode = 1;
            }
        }
        catch (HttpRequestException)
        {
            Environment.ExitCode = 1;
        }
        catch (TaskCanceledException)
        {
            Environment.ExitCode = 1;
        }
        return true;
    }
}
