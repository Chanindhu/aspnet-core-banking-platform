using BankWebApi.Data;
using BankWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Route("api/accounts/{accountNumber}")]
    public class TransactionsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public TransactionsController(AppDbContext db) { _db = db; }

        public record TxDto(decimal Amount, string? Note);

        // POST /api/accounts/{accountNumber}/deposit
        [HttpPost("deposit")]
        public async Task<IActionResult> Deposit(string accountNumber, TxDto dto)
        {
            if (dto.Amount <= 0) return BadRequest("Amount must be > 0.");

            using var tx = await _db.Database.BeginTransactionAsync();

            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound("Account not found.");

            acc.Balance += dto.Amount;

            _db.Transactions.Add(new Transaction
            {
                AccountId = acc.Id,
                Type = "Deposit",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = acc.Balance,
                OccurredAt = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { accountNumber = acc.AccountNumber, balance = acc.Balance });
        }

        // POST /api/accounts/{accountNumber}/withdraw
        [HttpPost("withdraw")]
        public async Task<IActionResult> Withdraw(string accountNumber, TxDto dto)
        {
            if (dto.Amount <= 0) return BadRequest("Amount must be > 0.");

            using var tx = await _db.Database.BeginTransactionAsync();

            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound("Account not found.");
            if (acc.Balance < dto.Amount) return BadRequest("Insufficient funds.");

            acc.Balance -= dto.Amount;

            _db.Transactions.Add(new Transaction
            {
                AccountId = acc.Id,
                Type = "Withdraw",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = acc.Balance,
                OccurredAt = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { accountNumber = acc.AccountNumber, balance = acc.Balance });
        }

        // GET /api/accounts/{accountNumber}/transactions?from=&to=
        [HttpGet("transactions")]
        public async Task<ActionResult<IEnumerable<Transaction>>> History(
            string accountNumber, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound("Account not found.");

            var q = _db.Transactions.AsNoTracking().Where(t => t.AccountId == acc.Id);

            if (from.HasValue) q = q.Where(t => t.OccurredAt >= from.Value);
            if (to.HasValue) q = q.Where(t => t.OccurredAt <= to.Value);

            return Ok(await q.OrderBy(t => t.OccurredAt).ToListAsync());
        }

        // GET /api/accounts/{accountNumber}/balance
        [HttpGet("balance")]
        public async Task<ActionResult<object>> GetBalance(string accountNumber)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            return acc is null ? NotFound("Account not found.") : Ok(new { accountNumber, balance = acc.Balance });
        }
    }
}
