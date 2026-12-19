namespace VyshMarket.Shared;

public sealed class PaymentRequest
{
    public Guid OrderId { get; }
    public string UserId { get; }
    public long AmountKopecks { get; }

    public PaymentRequest(Guid orderId, string userId, long amountKopecks)
    {
        OrderId = orderId;
        UserId = userId;
        AmountKopecks = amountKopecks;
    }
}

public sealed class PaymentResult
{
    public Guid OrderId { get; }
    public bool Paid { get; }
    public string? Reason { get; }

    public PaymentResult(Guid orderId, bool paid, string? reason)
    {
        OrderId = orderId;
        Paid = paid;
        Reason = reason;
    }
}

public sealed class OutboxMessage
{
    public Guid OrderId { get; }
    public string Payload { get; }

    public OutboxMessage(Guid orderId, string payload)
    {
        OrderId = orderId;
        Payload = payload;
    }
}

public static class Money
{
    public static bool IsValid(decimal amount)
    {
        return amount > 0 && amount <= long.MaxValue / 100m && decimal.Round(amount, 2) == amount;
    }

    public static long ToKopecks(decimal amount)
    {
        if (!IsValid(amount))
        {
            throw new ArgumentOutOfRangeException(nameof(amount));
        }

        return (long)(amount * 100);
    }
}
