namespace BankWebMvc.Models
{
    public class AdminUserDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string? Address { get; set; }
        public string? Phone { get; set; }
        public string? PictureUrl { get; set; }
        public string PasswordHash { get; set; } = "";
        public string Role { get; set; } = "User";
        public string? Status { get; set; }
        public bool? IsActive { get; set; }
    }

    public class AccountDto
    {
        public int Id { get; set; }
        public string AccountNumber { get; set; } = "";
        public int UserId { get; set; }
        public decimal Balance { get; set; }
        public string Currency { get; set; } = "AUD";
        public string Status { get; set; } = "Active";
    }

    public class TxRowDto
    {
        public int Id { get; set; }
        public string Type { get; set; } = "";
        public decimal Amount { get; set; }
        public DateTime OccurredAt { get; set; }
        public string? Note { get; set; }
        public decimal BalanceAfter { get; set; }
        public string AccountNumber { get; set; } = "";
        public int UserId { get; set; }
    }

    // Activity history row
    public class AuditDto
    {
        public int Id { get; set; }
        public string Action { get; set; } = "";
        public string? Details { get; set; }
        public DateTime PerformedAt { get; set; }

        public int? PerformedByUserId { get; set; }
        public string? PerformedByName { get; set; }

        public int? TargetUserId { get; set; }
        public string? TargetUserName { get; set; }
        public string? TargetAccountNumber { get; set; }
    }
}
