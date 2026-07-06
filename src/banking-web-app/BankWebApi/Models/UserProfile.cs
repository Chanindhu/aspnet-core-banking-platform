using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BankWebApi.Models
{
    public class UserProfile
    {
        public int Id { get; set; }

        [Required, MaxLength(20)]
        public string Role { get; set; } = "User";

        [Required, MaxLength(100)]
        public string Name { get; set; } = "";

        [Required, MaxLength(255), EmailAddress]
        public string Email { get; set; } = "";

        [MaxLength(200)]
        public string? Address { get; set; }

        [MaxLength(30), Phone]
        public string? Phone { get; set; }

        [MaxLength(300)]
        public string? PictureUrl { get; set; }

        [Required, MaxLength(200)]
        public string PasswordHash { get; set; } = "";

        /// <summary>
        /// Account status persisted in DB. Expected values: "Active" or "Deactivated".
        /// </summary>
        [Required, MaxLength(20)]
        public string Status { get; set; } = "Active";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Convenience flag derived from Status; not stored in DB.
        /// Useful for clients that expect a boolean.
        /// </summary>
        [NotMapped]
        public bool IsActive => string.Equals(Status, "Active", StringComparison.OrdinalIgnoreCase);
    }
}
