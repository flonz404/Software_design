using System.Text.Json;
using Microsoft.Data.Sqlite;
using VyshMarket.Shared;

namespace VyshMarket.Payments;

public sealed class PaymentsDatabase : MarketDatabase
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS accounts (
            user_id TEXT PRIMARY KEY,
            balance INTEGER NOT NULL DEFAULT 0 CHECK (balance >= 0)
        ) STRICT;
        CREATE TABLE IF NOT EXISTS inbox (
            order_id TEXT PRIMARY KEY,
            user_id TEXT NOT NULL,
            amount INTEGER NOT NULL CHECK (amount > 0)
        ) STRICT;
        """;

    public override string IncomingQueue
    {
        get
        {
            return Requests;
        }
    }

    public override string OutgoingQueue
    {
        get
        {
            return Results;
        }
    }

    public PaymentsDatabase(string directory) : base(directory, "payments.db", Schema)
    {
    }

    public bool CreateAccount(string userId)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO accounts(user_id) VALUES ($user) ON CONFLICT(user_id) DO NOTHING";
        command.Parameters.AddWithValue("$user", userId);
        return command.ExecuteNonQuery() == 1;
    }

    public decimal? Balance(string userId)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT balance FROM accounts WHERE user_id = $user";
        command.Parameters.AddWithValue("$user", userId);
        return ReadBalance(command);
    }

    public decimal? TopUp(string userId, decimal amount)
    {
        long kopecks = Money.ToKopecks(amount);
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE accounts SET balance = balance + $amount
            WHERE user_id = $user AND balance <= $limit
            RETURNING balance
            """;
        command.Parameters.AddWithValue("$amount", kopecks);
        command.Parameters.AddWithValue("$limit", long.MaxValue - kopecks);
        command.Parameters.AddWithValue("$user", userId);
        return ReadBalance(command);
    }

    private static decimal? ReadBalance(SqliteCommand command)
    {
        object? result = command.ExecuteScalar();
        if (result == null)
        {
            return null;
        }

        long kopecks = (long)result;
        return kopecks / 100m;
    }

    public override void Handle(string payload)
    {
        PaymentRequest? request = JsonSerializer.Deserialize<PaymentRequest>(payload);
        if (request == null || request.OrderId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.UserId) || request.AmountKopecks <= 0)
        {
            throw new JsonException("Некорректный запрос оплаты");
        }

        using SqliteConnection connection = Open();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand inbox = CreateCommand(transaction);
        inbox.CommandText = """
            INSERT INTO inbox(order_id, user_id, amount) VALUES ($id, $user, $amount)
            ON CONFLICT(order_id) DO NOTHING
            """;
        inbox.Parameters.AddWithValue("$id", request.OrderId.ToString());
        inbox.Parameters.AddWithValue("$user", request.UserId);
        inbox.Parameters.AddWithValue("$amount", request.AmountKopecks);
        if (inbox.ExecuteNonQuery() == 0)
        {
            transaction.Commit();
            return;
        }

        PaymentResult result = Charge(transaction, request);
        Enqueue(transaction, request.OrderId, result);
        transaction.Commit();
    }

    private static PaymentResult Charge(SqliteTransaction transaction, PaymentRequest request)
    {
        using SqliteCommand command = CreateCommand(transaction);
        command.CommandText = """
            UPDATE accounts SET balance = balance - $amount
            WHERE user_id = $user AND balance >= $amount
            """;
        command.Parameters.AddWithValue("$user", request.UserId);
        command.Parameters.AddWithValue("$amount", request.AmountKopecks);
        if (command.ExecuteNonQuery() == 1)
        {
            return new PaymentResult(request.OrderId, true, null);
        }

        command.CommandText = "SELECT 1 FROM accounts WHERE user_id = $user";
        if (command.ExecuteScalar() == null)
        {
            return new PaymentResult(request.OrderId, false, "ACCOUNT_NOT_FOUND");
        }

        return new PaymentResult(request.OrderId, false, "INSUFFICIENT_FUNDS");
    }
}
