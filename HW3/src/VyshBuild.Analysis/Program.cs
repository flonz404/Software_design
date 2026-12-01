using VyshBuild.Shared;

namespace VyshBuild.Analysis;

public static class Program
{
    public static async Task Main(string[] args)
    {
        if (await ServiceSetup.IsHealthProbeAsync(args))
        {
            return;
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        ServiceSetup.Configure(builder);
        builder.Services.AddSingleton<SubmissionRepository>(CreateRepository);
        builder.Services.AddSingleton<ZipAnalyzer>();
        builder.Services.AddSingleton<AnalysisService>();
        builder.Services.AddSingleton<RemoteService>();
        builder.Services.AddHttpClient("Store", ConfigureStore);
        WebApplication app = builder.Build();
        app.UseMiddleware<ErrorMiddleware>();
        app.MapControllers();
        app.MapHealthChecks("/health");
        await app.RunAsync();
    }

    private static SubmissionRepository CreateRepository(IServiceProvider services)
    {
        IConfiguration configuration = services.GetRequiredService<IConfiguration>();
        return new SubmissionRepository(configuration["DataDirectory"] ?? "data/analysis");
    }

    private static void ConfigureStore(IServiceProvider services, HttpClient client)
    {
        IConfiguration configuration = services.GetRequiredService<IConfiguration>();
        client.BaseAddress = new Uri(configuration["Services:Store"] ?? "http://localhost:5081/");
        client.Timeout = TimeSpan.FromSeconds(8);
        client.MaxResponseContentBufferSize = InputRules.MaxRequestBytes;
    }
}
