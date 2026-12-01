using VyshBuild.Shared;

namespace VyshBuild.Gateway;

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
        builder.Services.AddSingleton<RemoteService>();
        builder.Services.AddSingleton<SubmissionWorkflow>();
        builder.Services.AddHttpClient("Store", ConfigureStore);
        builder.Services.AddHttpClient("Analysis", ConfigureAnalysis);
        WebApplication app = builder.Build();
        app.UseMiddleware<ErrorMiddleware>();
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.MapControllers();
        app.MapHealthChecks("/health");
        await app.RunAsync();
    }

    private static void ConfigureStore(IServiceProvider services, HttpClient client)
    {
        IConfiguration configuration = services.GetRequiredService<IConfiguration>();
        client.BaseAddress = new Uri(configuration["Services:Store"] ?? "http://localhost:5081/");
        client.Timeout = TimeSpan.FromSeconds(8);
        client.MaxResponseContentBufferSize = InputRules.MaxRequestBytes;
    }

    private static void ConfigureAnalysis(IServiceProvider services, HttpClient client)
    {
        IConfiguration configuration = services.GetRequiredService<IConfiguration>();
        client.BaseAddress = new Uri(configuration["Services:Analysis"] ?? "http://localhost:5082/");
        client.Timeout = TimeSpan.FromSeconds(20);
        client.MaxResponseContentBufferSize = InputRules.MaxRequestBytes;
    }
}
