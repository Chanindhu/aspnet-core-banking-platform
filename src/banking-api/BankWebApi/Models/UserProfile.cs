using System;
using System.ComponentModel.DataAnnotations;

namespace BankWebApi.Models
{
    public class UserProfile
    {
        public int Id { get; set; }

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

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
