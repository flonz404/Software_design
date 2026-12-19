using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace VyshMarket.Shared;

public sealed class BrokerWorker : BackgroundService
{
    private readonly MarketDatabase _database;
    private readonly ILogger<BrokerWorker> _logger;
    private readonly ConnectionFactory _factory;

    public BrokerWorker(MarketDatabase database, IConfiguration config, ILogger<BrokerWorker> logger)
    {
        _database = database;
        _logger = logger;
        string? host = config["RabbitHost"];
        if (host == null)
        {
            host = "localhost";
        }

        _factory = new ConnectionFactory
        {
            HostName = host,
            UserName = "market",
            Password = "market",
            AutomaticRecoveryEnabled = false
        };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }

                _logger.LogWarning("Обмен приостановлен: {Message}. Повтор через 2 секунды.", ex.Message);
                await Task.Delay(2000, stoppingToken);
            }
        }
    }

    private async Task RunAsync(CancellationToken token)
    {
        await using IConnection connection = await _factory.CreateConnectionAsync(token);
        CreateChannelOptions options = new CreateChannelOptions(true, true);
        await using IChannel channel = await connection.CreateChannelAsync(options, token);

        string[] queues = { MarketDatabase.Requests, MarketDatabase.Results };
        foreach (string queue in queues)
        {
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false,
                autoDelete: false, cancellationToken: token);
        }

        _logger.LogInformation("Подключились к RabbitMQ, очередь {Queue}", _database.IncomingQueue);
        while (!token.IsCancellationRequested)
        {
            OutboxMessage? message = _database.NextMessage();
            if (message != null)
            {
                await PublishAsync(channel, message, token);
            }

            BasicGetResult? delivery = await channel.BasicGetAsync(_database.IncomingQueue, false, token);
            if (delivery != null)
            {
                await ReceiveAsync(channel, delivery, token);
            }
            else if (message == null)
            {
                await Task.Delay(150, token);
            }
        }
    }

    private async Task PublishAsync(IChannel channel, OutboxMessage message, CancellationToken token)
    {
        BasicProperties properties = new BasicProperties
        {
            Persistent = true,
            MessageId = message.OrderId.ToString(),
            ContentType = "application/json"
        };

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await channel.BasicPublishAsync("", _database.OutgoingQueue, true, properties,
            Encoding.UTF8.GetBytes(message.Payload), timeout.Token);
        _database.MarkSent(message.OrderId);
    }

    private async Task ReceiveAsync(IChannel channel, BasicGetResult delivery, CancellationToken token)
    {
        try
        {
            _database.Handle(Encoding.UTF8.GetString(delivery.Body.Span));
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Неверный формат сообщения в {Queue}", _database.IncomingQueue);
            await channel.BasicRejectAsync(delivery.DeliveryTag, false, token);
            return;
        }

        await channel.BasicAckAsync(delivery.DeliveryTag, false, token);
    }
}
