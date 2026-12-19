using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using VyshMarket.Shared;

namespace VyshMarket.Orders;

[ApiController]
[Route("orders")]
public sealed class OrdersController : ControllerBase
{
    private readonly OrdersDatabase _database;

    public OrdersController(OrdersDatabase database)
    {
        _database = database;
    }

    [HttpPost]
    public ActionResult<Order> Create([FromQuery(Name = "user_id"), Required, StringLength(64)] string userId,
        CreateOrder request)
    {
        if (!Money.IsValid(request.Amount))
        {
            return BadRequest(new { error = "Укажите положительную сумму в рублях с точностью до копейки." });
        }

        Order order = _database.Create(userId, request.Amount, request.Description.Trim());
        return AcceptedAtAction(nameof(Get), new { id = order.Id, user_id = userId }, order);
    }

    [HttpGet]
    public ActionResult<List<Order>> List([FromQuery(Name = "user_id"), Required, StringLength(64)] string userId)
    {
        return _database.GetOrders(userId);
    }

    [HttpGet("{id:guid}")]
    public ActionResult<Order> Get(Guid id, [FromQuery(Name = "user_id"), Required, StringLength(64)] string userId)
    {
        List<Order> orders = _database.GetOrders(userId, id);
        if (orders.Count == 0)
        {
            return NotFound(new { error = "Заказ не найден." });
        }

        return orders[0];
    }
}
