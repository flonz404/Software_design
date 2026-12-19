using System.Text.Json;
using Microsoft.Data.Sqlite;
using VyshMarket.Shared;

namespace VyshMarket.Orders;

public sealed class OrdersDatabase : MarketDatabase
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS orders (
            id TEXT PRIMARY KEY,
            user_id TEXT NOT NULL,
            amount INTEGER NOT NULL CHECK (amount > 0),
            description TEXT NOT NULL,
            status TEXT NOT NULL CHECK (status IN ('NEW', 'FINISHED', 'CANCELLED')),
            reason TEXT
        );
        CREATE INDEX IF NOT EXISTS orders_by_user ON orders(user_id);
        """;

    public override string IncomingQueue
    {
        get
        {
            return Results;
        }
    }

    public override string OutgoingQueue
    {
        get
        {
            return Requests;
        }
    }

    public OrdersDatabase(string directory) : base(directory, "orders.db", Schema)
    {
    }

    public Order Create(string userId, decimal amount, string description)
    {
        long kopecks = Money.ToKopecks(amount);
        Guid id = Guid.NewGuid();
        using SqliteConnection connection = Open();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = CreateCommand(transaction);
        command.CommandText = """
            INSERT INTO orders(id, user_id, amount, description, status)
            VALUES ($id, $user, $amount, $description, 'NEW')
            """;
        command.Parameters.AddWithValue("$id", id.ToString());
        command.Parameters.AddWithValue("$user", userId);
        command.Parameters.AddWithValue("$amount", kopecks);
        command.Parameters.AddWithValue("$description", description);
        command.ExecuteNonQuery();

        Enqueue(transaction, id, new PaymentRequest(id, userId, kopecks));
        transaction.Commit();
        return new Order(id, userId, amount, description, "NEW", null);
    }

    public List<Order> GetOrders(string userId, Guid? id = null)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, amount, description, status, reason FROM orders WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        if (id.HasValue)
        {
            command.CommandText += " AND id = $id";
            command.Parameters.AddWithValue("$id", id.Value.ToString());
        }

        command.CommandText += " ORDER BY rowid DESC";
        using SqliteDataReader reader = command.ExecuteReader();
        List<Order> orders = new List<Order>();
        while (reader.Read())
        {
            Guid orderId = reader.GetGuid(0);
            decimal amount = reader.GetInt64(1) / 100m;
            string description = reader.GetString(2);
            string status = reader.GetString(3);
            string? reason = null;
            if (!reader.IsDBNull(4))
            {
                reason = reader.GetString(4);
            }

            orders.Add(new Order(orderId, userId, amount, description, status, reason));
        }

        return orders;
    }

    public override void Handle(string payload)
    {
        PaymentResult? result = JsonSerializer.Deserialize<PaymentResult>(payload);
        if (result == null || result.OrderId == Guid.Empty)
        {
            throw new JsonException("Не указан заказ");
        }

        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE orders SET status = $status, reason = $reason
            WHERE id = $id AND status = 'NEW'
            """;
        string status = "CANCELLED";
        if (result.Paid)
        {
            status = "FINISHED";
        }

        command.Parameters.AddWithValue("$status", status);
        if (result.Reason == null)
        {
            command.Parameters.AddWithValue("$reason", DBNull.Value);
        }
        else
        {
            command.Parameters.AddWithValue("$reason", result.Reason);
        }

        command.Parameters.AddWithValue("$id", result.OrderId.ToString());
        command.ExecuteNonQuery();
    }
}
