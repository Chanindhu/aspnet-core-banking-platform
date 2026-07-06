using System;
using System.ComponentModel.DataAnnotations;

namespace BankWebApi.Models
{
    public class Account
    {
        public int Id { get; set; }

        [Required, MaxLength(32)]
        public string AccountNumber { get; set; } = "";

        // FK → UserProfile
        public int UserId { get; set; }
        public UserProfile? User { get; set; }

        // Money → decimal
        [Range(0, 1000000000)]
        public decimal Balance { get; set; } = 0m;

        [Required, MaxLength(3)]
        public string Currency { get; set; } = "AUD";

        [Required, MaxLength(20)]
        public string Status { get; set; } = "Active";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
