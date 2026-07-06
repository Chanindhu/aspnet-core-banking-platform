namespace BankWebMvc.Models
{
    public class UserDto
    {
        public int Id { get; set; }

        public string Email { get; set; } = "";
        public string? Name { get; set; }
        public string? Phone { get; set; }
        public string? Address { get; set; }
        public string? PictureUrl { get; set; }

        // In this assignment, plain string is used as the stored secret
        public string? PasswordHash { get; set; }

        public string Role { get; set; } = "User";

        // Optional flags used for deactivate/activate support
        public bool? IsActive { get; set; }          // if your API has it
        public string? Status { get; set; }          // e.g., "Active" / "Inactive"

        public DateTime? CreatedAt { get; set; }
    }
}
