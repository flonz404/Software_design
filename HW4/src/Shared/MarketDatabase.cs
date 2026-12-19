using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace VyshMarket.Shared;

public abstract class MarketDatabase
{
    private readonly string _connectionString;

    public const string Requests = "payment.requests";
    public const string Results = "payment.results";

    public abstract string IncomingQueue { get; }
    public abstract string OutgoingQueue { get; }
    public abstract void Handle(string payload);

    protected MarketDatabase(string directory, string file, string schema)
    {
        Directory.CreateDirectory(directory);
        SqliteConnectionStringBuilder settings = new SqliteConnectionStringBuilder();
        settings.DataSource = Path.Combine(directory, file);
        _connectionString = settings.ToString();

        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS outbox (
                order_id TEXT NOT NULL UNIQUE,
                payload TEXT NOT NULL
            );
            """ + schema;
        command.ExecuteNonQuery();
    }

    protected SqliteConnection Open()
    {
        SqliteConnection connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    protected static SqliteCommand CreateCommand(SqliteTransaction transaction)
    {
        SqliteConnection? connection = transaction.Connection;
        if (connection == null)
        {
            throw new InvalidOperationException("Транзакция уже завершена.");
        }

        SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        return command;
    }

    protected static void Enqueue(SqliteTransaction transaction, Guid orderId, object message)
    {
        using SqliteCommand command = CreateCommand(transaction);
        command.CommandText = "INSERT INTO outbox(order_id, payload) VALUES ($id, $payload)";
        command.Parameters.AddWithValue("$id", orderId.ToString());
        command.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(message));
        command.ExecuteNonQuery();
    }

    public OutboxMessage? NextMessage()
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT order_id, payload FROM outbox ORDER BY rowid LIMIT 1";
        using SqliteDataReader reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new OutboxMessage(reader.GetGuid(0), reader.GetString(1));
    }

    public void MarkSent(Guid orderId)
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM outbox WHERE order_id = $id";
        command.Parameters.AddWithValue("$id", orderId.ToString());
        command.ExecuteNonQuery();
    }
}
