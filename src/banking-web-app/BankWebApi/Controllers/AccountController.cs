using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using BankWebApi.Data;
using BankWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AccountsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public AccountsController(AppDbContext db) { _db = db; }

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

        public record CreateAccountDto(int UserId, string Currency, string? Status, string? AccountNumber, decimal? InitialBalance);
        public record UpdateAccountDto(string? Currency, string? Status);

        [HttpPost]
        public async Task<ActionResult<Account>> Create(CreateAccountDto dto)
        {
            var exists = await _db.UserProfiles.AnyAsync(u => u.Id == dto.UserId);
            if (!exists) return NotFound("User not found.");

            string accountNumber;
            if (!string.IsNullOrWhiteSpace(dto.AccountNumber))
            {
                accountNumber = dto.AccountNumber.Trim();
                var dupe = await _db.Accounts.AnyAsync(a => a.AccountNumber == accountNumber);
                if (dupe) return Conflict("Account number already exists.");
            }
            else
            {
                accountNumber = await GenerateUniqueAccountNumberAsync();
            }

            var account = new Account
            {
                UserId = dto.UserId,
                AccountNumber = accountNumber,
                Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "AUD" : dto.Currency.Trim().ToUpperInvariant(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status.Trim(),
                Balance = 0m
            };

            _db.Accounts.Add(account);
            await _db.SaveChangesAsync();

            if (dto.InitialBalance.HasValue && dto.InitialBalance.Value > 0m)
            {
                account.Balance += dto.InitialBalance.Value;

                _db.Transactions.Add(new Transaction
                {
                    AccountId = account.Id,
                    Type = "Deposit",
                    Amount = dto.InitialBalance.Value,
                    Note = "Opening deposit",
                    BalanceAfter = account.Balance,
                    OccurredAt = DateTime.UtcNow
                });

                await _db.SaveChangesAsync();
            }

            AddAudit("AccountCreate", "Account", account.Id, CallerId(),
                $"acct={account.AccountNumber}; userId={account.UserId}; init={dto.InitialBalance ?? 0m} {account.Currency}; status={account.Status}");
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetByAccountNumber), new { accountNumber = account.AccountNumber }, account);
        }

        [HttpGet("{accountNumber}")]
        public async Task<ActionResult<Account>> GetByAccountNumber(string accountNumber)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            return acc is null ? NotFound() : acc;
        }

        // ✅ Lightweight summary used by Business to check ownership/exists
        [HttpGet("{accountNumber}/summary")]
        public async Task<ActionResult<object>> GetSummary(string accountNumber)
        {
            var a = await _db.Accounts
                .Where(x => x.AccountNumber == accountNumber)
                .Select(x => new { x.Id, x.UserId, x.AccountNumber, x.Balance, x.Status })
                .SingleOrDefaultAsync();

            return a is null ? NotFound("Account not found.") : Ok(a);
        }

        [HttpPut("{accountNumber}")]
        public async Task<IActionResult> Update(string accountNumber, UpdateAccountDto dto)
        {
            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound();

            var notes = new List<string>();

            if (!string.IsNullOrWhiteSpace(dto.Currency))
            {
                notes.Add($"Currency:{acc.Currency}->{dto.Currency.Trim().ToUpperInvariant()}");
                acc.Currency = dto.Currency.Trim().ToUpperInvariant();
            }

            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                notes.Add($"Status:{acc.Status}->{dto.Status.Trim()}");
                acc.Status = dto.Status.Trim();
            }

            await _db.SaveChangesAsync();

            if (notes.Count > 0)
            {
                AddAudit("AccountUpdate", "Account", acc.Id, CallerId(), string.Join("; ", notes));
                await _db.SaveChangesAsync();
            }

            return NoContent();
        }

        // NEW: Admin endpoint used by MVC to toggle/freeze accounts with auditing
        public record SetAccountStatusDto(string? Status, int? PerformedByUserId);

        [HttpPost("/api/admin/accounts/{accountNumber}/status")]
        public async Task<IActionResult> SetStatusAdmin([FromRoute] string accountNumber, [FromBody] SetAccountStatusDto dto)
        {
            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound("Account not found.");

            if (!string.IsNullOrWhiteSpace(dto.Status))
                acc.Status = dto.Status.Trim();

            await _db.SaveChangesAsync();

            AddAudit("AccountStatusChanged", "Account", acc.Id, dto.PerformedByUserId ?? CallerId(), $"Status => {acc.Status}");
            await _db.SaveChangesAsync();

            return NoContent();
        }

        [HttpDelete("{accountNumber}")]
        public async Task<IActionResult> Delete(string accountNumber)
        {
            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound();

            AddAudit("AccountDelete", "Account", acc.Id, CallerId(), $"acct={acc.AccountNumber}; userId={acc.UserId}");
            _db.Accounts.Remove(acc);

            await _db.SaveChangesAsync();
            return NoContent();
        }

        private async Task<string> GenerateUniqueAccountNumberAsync()
        {
            while (true)
            {
                var candidate = "ACCT" + RandomNumberGenerator.GetInt32(10000000, 99999999);
                var exists = await _db.Accounts.AnyAsync(a => a.AccountNumber == candidate);
                if (!exists) return candidate;
            }
        }

        [HttpGet("suggest-number")]
        public async Task<ActionResult<object>> SuggestNumber()
        {
            var num = await GenerateUniqueAccountNumberAsync();
            return Ok(new { accountNumber = num });
        }

        [HttpGet("by-user/{userId:int}")]
        public async Task<ActionResult<IEnumerable<Account>>> GetByUser(int userId)
        {
            var exists = await _db.UserProfiles.AnyAsync(u => u.Id == userId);
            if (!exists) return NotFound("User not found.");

            var accounts = await _db.Accounts.AsNoTracking()
                                             .Where(a => a.UserId == userId)
                                             .OrderBy(a => a.Id)
                                             .ToListAsync();
            return Ok(accounts);
        }
    }
}
