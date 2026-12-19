using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using VyshMarket.Shared;

namespace VyshMarket.Payments;

[ApiController]
[Route("accounts")]
public sealed class AccountsController : ControllerBase
{
    private readonly PaymentsDatabase _database;

    public AccountsController(PaymentsDatabase database)
    {
        _database = database;
    }

    [HttpPost]
    public ActionResult<Account> Create([FromQuery(Name = "user_id"), Required, StringLength(64)] string userId)
    {
        if (!_database.CreateAccount(userId))
        {
            return Conflict(new { error = "Счёт уже существует." });
        }

        return CreatedAtAction(nameof(Balance), new { user_id = userId }, new Account(userId, 0));
    }

    [HttpGet("balance")]
    public ActionResult<Account> Balance([FromQuery(Name = "user_id"), Required, StringLength(64)] string userId)
    {
        decimal? balance = _database.Balance(userId);
        if (!balance.HasValue)
        {
            return NotFound(new { error = "Счёт не найден." });
        }

        return new Account(userId, balance.Value);
    }

    [HttpPost("top-up")]
    public ActionResult<Account> TopUp([FromQuery(Name = "user_id"), Required, StringLength(64)] string userId,
        TopUpRequest request)
    {
        if (!Money.IsValid(request.Amount))
        {
            return BadRequest(new { error = "Укажите положительную сумму в рублях с точностью до копейки." });
        }

        decimal? balance = _database.TopUp(userId, request.Amount);
        if (balance.HasValue)
        {
            return new Account(userId, balance.Value);
        }

        if (_database.Balance(userId) == null)
        {
            return NotFound(new { error = "Счёт не найден." });
        }

        return BadRequest(new { error = "Превышен допустимый баланс." });
    }
}
