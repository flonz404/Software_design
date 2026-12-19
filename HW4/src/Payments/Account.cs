namespace VyshMarket.Payments;

public sealed class Account
{
    public string UserId { get; }
    public decimal Balance { get; }

    public Account(string userId, decimal balance)
    {
        UserId = userId;
        Balance = balance;
    }
}
