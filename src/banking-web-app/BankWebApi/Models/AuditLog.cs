namespace BankWebApi.Models
{
    public class AuditLog
    {
        public int Id { get; set; }
        public string Action { get; set; } = "";          // e.g., "UserCreate","UserUpdate","ResetPassword","AccountStatus"
        public string Entity { get; set; } = "";          // e.g., "User","Account"
        public int? EntityId { get; set; }                // user id or account id (optional)
        public int? PerformedByUserId { get; set; }       // the admin's user id (if you pass it)
        public DateTime PerformedAt { get; set; } = DateTime.UtcNow;
        public string? Details { get; set; }              // free text (email, accountNumber, old->new values)
    }
}
