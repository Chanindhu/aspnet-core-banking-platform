using System.Security.Cryptography;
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

        public record CreateAccountDto(int UserId, string Currency, string? Status);
        public record UpdateAccountDto(string? Currency, string? Status);

        [HttpPost]
        public async Task<ActionResult<Account>> Create(CreateAccountDto dto)
        {
            var exists = await _db.UserProfiles.AnyAsync(u => u.Id == dto.UserId);
            if (!exists) return NotFound("User not found.");

            var accountNumber = await GenerateUniqueAccountNumberAsync();
            var account = new Account
            {
                UserId = dto.UserId,
                AccountNumber = accountNumber,
                Currency = string.IsNullOrWhiteSpace(dto.Currency) ? "AUD" : dto.Currency.Trim().ToUpperInvariant(),
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status.Trim()
            };

            _db.Accounts.Add(account);
            await _db.SaveChangesAsync();
            return CreatedAtAction(nameof(GetByAccountNumber), new { accountNumber = account.AccountNumber }, account);
        }

        [HttpGet("{accountNumber}")]
        public async Task<ActionResult<Account>> GetByAccountNumber(string accountNumber)
        {
            var acc = await _db.Accounts.AsNoTracking().FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            return acc is null ? NotFound() : acc;
        }

        [HttpPut("{accountNumber}")]
        public async Task<IActionResult> Update(string accountNumber, UpdateAccountDto dto)
        {
            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound();

            if (!string.IsNullOrWhiteSpace(dto.Currency))
                acc.Currency = dto.Currency.Trim().ToUpperInvariant();

            if (!string.IsNullOrWhiteSpace(dto.Status))
                acc.Status = dto.Status.Trim();

            await _db.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{accountNumber}")]
        public async Task<IActionResult> Delete(string accountNumber)
        {
            var acc = await _db.Accounts.FirstOrDefaultAsync(a => a.AccountNumber == accountNumber);
            if (acc is null) return NotFound();

            _db.Accounts.Remove(acc);
            await _db.SaveChangesAsync();
            return NoContent();
        }

        // --- Day 2 endpoints moved to TransactionsController (below) ---

        private async Task<string> GenerateUniqueAccountNumberAsync()
        {
            while (true)
            {
                var candidate = "ACCT" + RandomNumberGenerator.GetInt32(10000000, 99999999);
                var exists = await _db.Accounts.AnyAsync(a => a.AccountNumber == candidate);
                if (!exists) return candidate;
            }
        }
    }
}
