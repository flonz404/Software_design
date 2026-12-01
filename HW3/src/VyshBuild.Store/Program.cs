using VyshBuild.Shared;

namespace VyshBuild.Store;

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
        builder.Services.AddSingleton<ArtifactStore>(CreateStore);
        WebApplication app = builder.Build();
        app.UseMiddleware<ErrorMiddleware>();
        app.MapControllers();
        app.MapHealthChecks("/health");
        await app.RunAsync();
    }

    private static ArtifactStore CreateStore(IServiceProvider services)
    {
        IConfiguration configuration = services.GetRequiredService<IConfiguration>();
        return new ArtifactStore(configuration["DataDirectory"] ?? "data/store");
    }
}
