using System.ComponentModel.DataAnnotations;

namespace VyshMarket.Orders;

public sealed class CreateOrder
{
    public decimal Amount { get; }

    [Required, StringLength(500)]
    public string Description { get; }

    public CreateOrder(decimal amount, string description)
    {
        Amount = amount;
        Description = description;
    }
}
