using System;
using System.ComponentModel.DataAnnotations;

namespace BankWebApi.Models
{
    public class Transaction
    {
        public int Id { get; set; }

        // FK → Account
        public int AccountId { get; set; }
        public Account? Account { get; set; }

        [Required, MaxLength(10)]
        public string Type { get; set; } = "Deposit"; // "Deposit" | "Withdraw"

        [Range(0.01, 1000000000)]
        public decimal Amount { get; set; }

        public DateTime OccurredAt { get; set; } = DateTime.UtcNow;

        [MaxLength(200)]
        public string? Note { get; set; }

        public decimal BalanceAfter { get; set; }
    }
}
