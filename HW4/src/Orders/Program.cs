using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using VyshMarket.Shared;

namespace VyshMarket.Orders;

public static class Program
{
    public static void Main(string[] args)
    {
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        string? directory = builder.Configuration["DataDirectory"];
        if (directory == null)
        {
            directory = "data";
        }

        OrdersDatabase database = new OrdersDatabase(directory);
        builder.Services.AddSingleton(database);
        builder.Services.AddSingleton<MarketDatabase>(database);
        builder.Services.AddHostedService<BrokerWorker>();
        builder.Services.AddControllers().AddJsonOptions(ConfigureJson);

        WebApplication app = builder.Build();
        app.MapControllers();
        app.Run();
    }

    private static void ConfigureJson(JsonOptions options)
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower;
    }
}
