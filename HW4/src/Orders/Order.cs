namespace VyshMarket.Orders;

public sealed class Order
{
    public Guid Id { get; }
    public string UserId { get; }
    public decimal Amount { get; }
    public string Description { get; }
    public string Status { get; }
    public string? Reason { get; }

    public Order(Guid id, string userId, decimal amount, string description, string status, string? reason)
    {
        Id = id;
        UserId = userId;
        Amount = amount;
        Description = description;
        Status = status;
        Reason = reason;
    }
}
