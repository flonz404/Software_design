namespace VyshMarket.Payments;

public sealed class TopUpRequest
{
    public decimal Amount { get; }

    public TopUpRequest(decimal amount)
    {
        Amount = amount;
    }
}
