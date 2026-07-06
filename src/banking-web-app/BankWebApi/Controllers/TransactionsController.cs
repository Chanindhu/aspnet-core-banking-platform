using System;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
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
        public record TransferDto(string FromAccountNumber, string ToAccountNumber, decimal Amount, string? Note);

        // 🔸 helpers
        private static bool IsActive(string? status) =>
            !string.IsNullOrWhiteSpace(status) &&
            status.Equals("Active", StringComparison.OrdinalIgnoreCase);

        private int? CallerId()
            => int.TryParse(Request.Headers["X-UserId"], out var cid) ? cid : (int?)null;

        private void AddAudit(string action, string entity, int? entityId, int? byUserId, string? details)
        {
            _db.AuditLogs.Add(new AuditLog
            {
                Action = action,
                Entity = entity,
                EntityId = entityId,
                PerformedByUserId = byUserId ?? CallerId(),
                PerformedAt = DateTime.UtcNow,
                Details = details
            });
        }

        // POST /api/transactions/transfer  (absolute route)
        [HttpPost("/api/transactions/transfer")]
        public async Task<IActionResult> Transfer([FromBody] TransferDto dto)
        {
            if (dto is null) return Problem(statusCode: 400, title: "Missing request body", detail: "Provide fromAccountNumber, toAccountNumber and amount.");
            if (string.IsNullOrWhiteSpace(dto.FromAccountNumber) || string.IsNullOrWhiteSpace(dto.ToAccountNumber))
                return Problem(statusCode: 400, title: "Account numbers required", detail: "Both From and To account numbers are required.");
            if (dto.FromAccountNumber == dto.ToAccountNumber)
                return Problem(statusCode: 400, title: "Invalid transfer", detail: "You cannot transfer to the same account.");
            if (dto.Amount <= 0) return Problem(statusCode: 400, title: "Invalid amount", detail: "Amount must be greater than zero.");

            await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            var from = await _db.Accounts.SingleOrDefaultAsync(a => a.AccountNumber == dto.FromAccountNumber);
            var to = await _db.Accounts.SingleOrDefaultAsync(a => a.AccountNumber == dto.ToAccountNumber);

            if (from is null || to is null)
                return NotFound(new ProblemDetails
                {
                    Title = "Account not found",
                    Detail = $"We couldn't find one or both account numbers.\nFrom: {dto.FromAccountNumber}\nTo: {dto.ToAccountNumber}",
                    Status = 404
                });

            // Withdrawals/transfers out blocked if source not Active
            if (!IsActive(from.Status))
                return Problem(statusCode: 403, title: "Account is frozen", detail: "Transfers and withdrawals are disabled for this account.");

            if (from.Balance < dto.Amount)
                return Problem(statusCode: 400, title: "Insufficient funds", detail: "The source account doesn't have enough balance.");

            var now = DateTime.UtcNow;

            from.Balance -= dto.Amount;
            to.Balance += dto.Amount;

            var txOut = new Transaction
            {
                AccountId = from.Id,
                Type = "TransferOut",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = from.Balance,
                OccurredAt = now
            };
            var txIn = new Transaction
            {
                AccountId = to.Id,
                Type = "TransferIn",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = to.Balance,
                OccurredAt = now
            };

            _db.Transactions.Add(txOut);
            _db.Transactions.Add(txIn);

            await _db.SaveChangesAsync();

            // 🔐 Audit both sides (single DB tx)
            AddAudit("Transfer", "Account", from.Id, CallerId(),
                $"from={from.AccountNumber} to={to.AccountNumber} amount={dto.Amount} {from.Currency}; fromBal={from.Balance}; note={(dto.Note ?? "")}");
            AddAudit("Transfer", "Account", to.Id, CallerId(),
                $"from={from.AccountNumber} to={to.AccountNumber} amount={dto.Amount} {to.Currency}; toBal={to.Balance}; note={(dto.Note ?? "")}");
            await _db.SaveChangesAsync();

            await tx.CommitAsync();

            return Ok(new
            {
                fromAccountNumber = from.AccountNumber,
                fromBalance = from.Balance,
                toAccountNumber = to.AccountNumber,
                toBalance = to.Balance,
                transactions = new[]
                {
                    new {
                        id = txOut.Id, accountNumber = from.AccountNumber, type = txOut.Type,
                        amount = txOut.Amount, note = txOut.Note, balanceAfter = txOut.BalanceAfter, occurredAt = txOut.OccurredAt
                    },
                    new {
                        id = txIn.Id, accountNumber = to.AccountNumber, type = txIn.Type,
                        amount = txIn.Amount, note = txIn.Note, balanceAfter = txIn.BalanceAfter, occurredAt = txIn.OccurredAt
                    }
                }
            });
        }

        // POST /api/accounts/{accountNumber}/deposit
        [HttpPost("deposit")]
        public async Task<IActionResult> Deposit(string accountNumber, [FromBody] TxDto dto)
        {
            if (dto.Amount <= 0) return Problem(statusCode: 400, title: "Invalid amount", detail: "Amount must be greater than zero.");

            using var tx = await _db.Database.BeginTransactionAsync();

            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null)
                return NotFound(new ProblemDetails
                {
                    Title = "Account not found",
                    Detail = $"Account {accountNumber} doesn't exist.",
                    Status = 404
                });

            acc.Balance += dto.Amount;

            var t = new Transaction
            {
                AccountId = acc.Id,
                Type = "Deposit",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = acc.Balance,
                OccurredAt = DateTime.UtcNow
            };

            _db.Transactions.Add(t);
            await _db.SaveChangesAsync();

            AddAudit("Deposit", "Account", acc.Id, CallerId(),
                $"{dto.Amount} {acc.Currency}; bal={acc.Balance}; note={(dto.Note ?? "")}");
            await _db.SaveChangesAsync();

            await tx.CommitAsync();

            return Ok(new { accountNumber = acc.AccountNumber, balance = acc.Balance, transactionId = t.Id, occurredAt = t.OccurredAt });
        }

        // POST /api/accounts/{accountNumber}/withdraw
        [HttpPost("withdraw")]
        public async Task<IActionResult> Withdraw(string accountNumber, [FromBody] TxDto dto)
        {
            if (dto.Amount <= 0) return Problem(statusCode: 400, title: "Invalid amount", detail: "Amount must be greater than zero.");

            using var tx = await _db.Database.BeginTransactionAsync();

            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null)
                return NotFound(new ProblemDetails
                {
                    Title = "Account not found",
                    Detail = $"Account {accountNumber} doesn't exist.",
                    Status = 404
                });

            if (!IsActive(acc.Status))
                return Problem(statusCode: 403, title: "Account is frozen", detail: "Transfers and withdrawals are disabled for this account.");

            if (acc.Balance < dto.Amount)
                return Problem(statusCode: 400, title: "Insufficient funds", detail: "This account doesn't have enough balance.");

            acc.Balance -= dto.Amount;

            var t = new Transaction
            {
                AccountId = acc.Id,
                Type = "Withdraw",
                Amount = dto.Amount,
                Note = dto.Note ?? "",
                BalanceAfter = acc.Balance,
                OccurredAt = DateTime.UtcNow
            };

            _db.Transactions.Add(t);
            await _db.SaveChangesAsync();

            AddAudit("Withdraw", "Account", acc.Id, CallerId(),
                $"{dto.Amount} {acc.Currency}; bal={acc.Balance}; note={(dto.Note ?? "")}");
            await _db.SaveChangesAsync();

            await tx.CommitAsync();

            return Ok(new { accountNumber = acc.AccountNumber, balance = acc.Balance, transactionId = t.Id, occurredAt = t.OccurredAt });
        }

        // GET /api/accounts/{accountNumber}/transactions?from=&to=
        [HttpGet("transactions")]
        public async Task<ActionResult<System.Collections.Generic.IEnumerable<Transaction>>> History(
            string accountNumber, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null)
                return NotFound(new ProblemDetails
                {
                    Title = "Account not found",
                    Detail = $"Account {accountNumber} doesn't exist.",
                    Status = 404
                });

            var q = _db.Transactions.AsNoTracking().Where(t => t.AccountId == acc.Id);

            if (from.HasValue) q = q.Where(t => t.OccurredAt >= from.Value);
            if (to.HasValue) q = q.Where(t => t.OccurredAt <= to.Value);

            return Ok(await q.OrderByDescending(t => t.OccurredAt).ToListAsync());
        }

        // GET /api/accounts/{accountNumber}/balance
        [HttpGet("balance")]
        public async Task<ActionResult<object>> GetBalance(string accountNumber)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null)
                return NotFound(new ProblemDetails
                {
                    Title = "Account not found",
                    Detail = $"Account {accountNumber} doesn't exist.",
                    Status = 404
                });

            return Ok(new { accountNumber, balance = acc.Balance });
        }
    }
}
