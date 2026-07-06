using BankWebApi.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Route("api/transactions")] // /api/transactions
    public class TransactionsQueryController : ControllerBase
    {
        private readonly AppDbContext _db;
        public TransactionsQueryController(AppDbContext db) => _db = db;

        // GET /api/transactions?userId=&accountNumber=&type=&from=&to=&page=&pageSize=&sort=
        [HttpGet]
        public async Task<ActionResult<IEnumerable<object>>> Query(
            [FromQuery] int? userId,
            [FromQuery] string? accountNumber,
            [FromQuery] string? type,            // "Deposit" or "Withdraw"
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 50,
            [FromQuery] string? sort = "date_desc")
        {
            var q = _db.Transactions.AsNoTracking()
                .Include(t => t.Account) // requires Transaction.Account nav property
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(accountNumber))
                q = q.Where(t => t.Account!.AccountNumber == accountNumber);

            if (userId.HasValue)
                q = q.Where(t => t.Account!.UserId == userId.Value);

            if (!string.IsNullOrWhiteSpace(type))
                q = q.Where(t => t.Type == type);

            if (from.HasValue) q = q.Where(t => t.OccurredAt >= from.Value);
            if (to.HasValue) q = q.Where(t => t.OccurredAt <= to.Value);

            q = sort switch
            {
                "amount_asc" => q.OrderBy(t => t.Amount),
                "amount_desc" => q.OrderByDescending(t => t.Amount),
                "date_asc" => q.OrderBy(t => t.OccurredAt),
                _ => q.OrderByDescending(t => t.OccurredAt) // date_desc
            };

            var items = await q
                .Skip(Math.Max(0, (page - 1) * pageSize))
                .Take(Math.Clamp(pageSize, 1, 200))
                .Select(t => new
                {
                    t.Id,
                    t.Type,
                    t.Amount,
                    t.OccurredAt,
                    t.Note,
                    t.BalanceAfter,
                    AccountNumber = t.Account!.AccountNumber,
                    UserId = t.Account!.UserId
                })
                .ToListAsync();

            return Ok(items);
        }
    }
}
