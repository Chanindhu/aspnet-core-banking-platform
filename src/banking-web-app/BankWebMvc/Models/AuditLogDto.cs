using System;

namespace BankWebMvc.Models
{
    public class AuditLogDto
    {
        public int Id { get; set; }
        public string Action { get; set; } = "";
        public string? Entity { get; set; }
        public int? EntityId { get; set; }
        public int? PerformedByUserId { get; set; }
        public DateTime PerformedAt { get; set; }
        public string? Details { get; set; }
    }
}
