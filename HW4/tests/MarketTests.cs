using System.Text.Json;
using Microsoft.Data.Sqlite;
using VyshMarket.Orders;
using VyshMarket.Payments;
using VyshMarket.Shared;
using Xunit;

namespace VyshMarket.Tests;

public sealed class MarketTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("market-").FullName;
    private readonly OrdersDatabase _orders;
    private readonly PaymentsDatabase _payments;

    public MarketTests()
    {
        _orders = new OrdersDatabase(_directory);
        _payments = new PaymentsDatabase(_directory);
    }

    [Fact]
    public void AccountIsUniqueAndTopUpsAreAtomic()
    {
        Assert.True(_payments.CreateAccount("user"));
        Parallel.For(0, 20, AddMoney);
        Assert.False(_payments.CreateAccount("user"));
        Assert.Equal(20.20m, _payments.Balance("user"));
        Assert.Null(_payments.TopUp("unknown", 1));
    }

    private void AddMoney(int index)
    {
        _payments.TopUp("user", 1.01m);
    }

    [Fact]
    public void DuplicateAfterRestartCannotChargeTwice()
    {
        _payments.CreateAccount("user");
        _payments.TopUp("user", 100);
        Order order = _orders.Create("user", 35.55m, "Книга");
        Assert.Equal("NEW", order.Status);
        Assert.Empty(_orders.GetOrders("other", order.Id));

        OrdersDatabase restarted = new OrdersDatabase(_directory);
        OutboxMessage request = Assert.IsType<OutboxMessage>(restarted.NextMessage());
        _payments.Handle(request.Payload);
        OutboxMessage result = Assert.IsType<OutboxMessage>(_payments.NextMessage());
        _payments.MarkSent(result.OrderId);

        PaymentsDatabase payments = new PaymentsDatabase(_directory);
        payments.Handle(request.Payload);
        Assert.Null(payments.NextMessage());
        Assert.Equal(64.45m, payments.Balance("user"));

        restarted.Handle(result.Payload);
        restarted.Handle(result.Payload);
        restarted.Handle(JsonSerializer.Serialize(new PaymentResult(order.Id, false, "INSUFFICIENT_FUNDS")));
        Assert.Equal("FINISHED", Assert.Single(restarted.GetOrders("user")).Status);
    }

    [Theory]
    [InlineData(true, "INSUFFICIENT_FUNDS")]
    [InlineData(false, "ACCOUNT_NOT_FOUND")]
    public void FailedPaymentStaysFinalAfterTopUp(bool hasAccount, string reason)
    {
        if (hasAccount)
        {
            _payments.CreateAccount("user");
        }

        _orders.Create("user", 10, "Кофе");
        OutboxMessage? request = _orders.NextMessage();
        Assert.NotNull(request);
        _payments.Handle(request.Payload);
        OutboxMessage? result = _payments.NextMessage();
        Assert.NotNull(result);
        _orders.Handle(result.Payload);
        Order order = Assert.Single(_orders.GetOrders("user"));
        Assert.Equal("CANCELLED", order.Status);
        Assert.Equal(reason, order.Reason);

        _payments.CreateAccount("user");
        _payments.TopUp("user", 20);
        _payments.Handle(request.Payload);
        Assert.Equal(20m, _payments.Balance("user"));
    }

    [Fact]
    public void ConcurrentPaymentsCannotOverdrawAccount()
    {
        _payments.CreateAccount("user");
        _payments.TopUp("user", 100);
        List<string> requests = new List<string>();
        for (int i = 0; i < 10; i++)
        {
            string payload = JsonSerializer.Serialize(new PaymentRequest(Guid.NewGuid(), "user", 3000));
            requests.Add(payload);
            requests.Add(payload);
        }

        Parallel.ForEach(requests, _payments.Handle);
        Assert.Equal(10m, _payments.Balance("user"));
        int paid = 0;
        int total = 0;
        OutboxMessage? message = _payments.NextMessage();
        while (message != null)
        {
            PaymentResult? result = JsonSerializer.Deserialize<PaymentResult>(message.Payload);
            Assert.NotNull(result);
            if (result.Paid)
            {
                paid++;
            }

            total++;
            _payments.MarkSent(message.OrderId);
            message = _payments.NextMessage();
        }

        Assert.Equal(3, paid);
        Assert.Equal(10, total);
    }

    [Fact]
    public void OutboxFailureRollsBackInboxAndDebit()
    {
        _payments.CreateAccount("user");
        _payments.TopUp("user", 50);
        _orders.Create("user", 10, "Блокнот");
        OutboxMessage? request = _orders.NextMessage();
        Assert.NotNull(request);
        using SqliteConnection connection = new SqliteConnection("Data Source=" + Path.Combine(_directory, "payments.db"));
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TRIGGER fail BEFORE INSERT ON outbox
            BEGIN SELECT RAISE(ABORT, 'outbox unavailable'); END;
            """;
        command.ExecuteNonQuery();

        void Process()
        {
            _payments.Handle(request.Payload);
        }

        Assert.Throws<SqliteException>(Process);
        Assert.Equal(50m, _payments.Balance("user"));
        Assert.Null(_payments.NextMessage());
        command.CommandText = "DROP TRIGGER fail";
        command.ExecuteNonQuery();
        Process();
        Assert.Equal(40m, _payments.Balance("user"));
        Assert.NotNull(_payments.NextMessage());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(0.001)]
    public void InvalidAmountsAreRejected(decimal amount)
    {
        Assert.False(Money.IsValid(amount));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_directory, true);
    }
}
