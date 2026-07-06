using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BankWebApi.Data;
using BankWebApi.Models;
using BankWebApi.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Produces("application/json")]
    [Route("api/users")]
    [Route("api/user")]
    public class UserController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly string _defaultPic;

        public UserController(AppDbContext db, IConfiguration config)
        {
            _db = db;
            // keep this; frontend maps /images/* to /uploads/profile/default-user.png
            _defaultPic = (config["Defaults:AvatarUrl"] ?? "/images/default-user.png").Trim();
        }

        // ---------- tiny helpers ----------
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

        // ---------- Request DTOs ----------
        public record CreateUserDto(
            string Name,
            string Email,
            string? Address,
            string? Phone,
            string? PictureUrl,
            string PasswordHash,
            string? Role,
            string? Status
        );

        public record UpdateUserDto(
            string? Name,
            string? Email,
            string? Address,
            string? Phone,
            string? PictureUrl,
            string? PasswordHash,
            string? Role,
            string? Status,
            bool? IsActive
        );

        public record SetUserStatusDto(
            string? Status,
            bool? IsActive,
            int? PerformedByUserId
        );

        public record ChangePasswordDto(string OldPassword, string NewPassword);

        // Admin reset password endpoint (kept for MVC compatibility)
        public record AdminResetPasswordDto(string? NewPasswordHash, string? NewPassword, int? PerformedByUserId);

        // ---------- Admin: reset password ----------
        [HttpPost("/api/admin/users/{id:int}/reset-password")]
        [Consumes("application/json")]
        public async Task<IActionResult> ResetPasswordAdmin([FromRoute] int id, [FromBody] AdminResetPasswordDto dto)
        {
            var user = await _db.UserProfiles.FirstOrDefaultAsync(x => x.Id == id);
            if (user is null) return NotFound("User not found.");

            var newValue = dto.NewPasswordHash ?? dto.NewPassword;
            if (string.IsNullOrWhiteSpace(newValue))
                return BadRequest("Provide NewPasswordHash or NewPassword.");

            // Assume incoming string is already a hash from the MVC.
            user.PasswordHash = newValue.Trim();
            await _db.SaveChangesAsync();

            AddAudit("UserPasswordReset", "UserProfile", user.Id, dto.PerformedByUserId ?? CallerId(), "by=admin");
            await _db.SaveChangesAsync();

            return NoContent();
        }

        // ---------- Create ----------
        [HttpPost]
        [Consumes("application/json")]
        public async Task<ActionResult<UserProfile>> Create([FromBody] CreateUserDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Email)) return BadRequest("Email is required.");
            var emailLower = dto.Email.Trim().ToLowerInvariant();

            if (await _db.UserProfiles.AnyAsync(u => u.Email.ToLower() == emailLower))
                return Conflict("Email already exists.");

            var pictureUrl = string.IsNullOrWhiteSpace(dto.PictureUrl)
                ? _defaultPic
                : dto.PictureUrl!.Trim();

            var user = new UserProfile
            {
                Name = dto.Name?.Trim() ?? "",
                Email = dto.Email.Trim(),
                Address = dto.Address,
                Phone = dto.Phone,
                PictureUrl = pictureUrl,
                PasswordHash = dto.PasswordHash,
                Role = string.IsNullOrWhiteSpace(dto.Role) ? "User" : dto.Role!,
                Status = string.IsNullOrWhiteSpace(dto.Status) ? "Active" : dto.Status!,
                CreatedAt = DateTime.UtcNow
            };

            _db.UserProfiles.Add(user);
            await _db.SaveChangesAsync(); // need Id for audit

            AddAudit("UserCreate", "UserProfile", user.Id, CallerId(),
                $"email={user.Email}; role={user.Role}; status={user.Status}");
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetById), new { id = user.Id }, user);
        }

        // ---------- Read ----------
        [HttpGet]
        public async Task<ActionResult<IEnumerable<UserProfile>>> GetAll()
        {
            var users = await _db.UserProfiles.AsNoTracking()
                                              .OrderBy(u => u.Id)
                                              .ToListAsync();
            return Ok(users);
        }

        [HttpGet("search")]
        public async Task<ActionResult<IEnumerable<UserProfile>>> Search([FromQuery] string q)
        {
            var query = _db.UserProfiles.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(q))
            {
                var pattern = $"%{q.Trim()}%";
                query = query.Where(u =>
                    EF.Functions.Like(u.Name, pattern) ||
                    EF.Functions.Like(u.Email, pattern) ||
                    EF.Functions.Like(u.Phone ?? string.Empty, pattern)
                );
            }

            var rows = await query.OrderBy(u => u.Id).ToListAsync();
            return Ok(rows);
        }

        [HttpGet("{id:int}")]
        public async Task<ActionResult<UserProfile>> GetById([FromRoute] int id)
        {
            var u = await _db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            return u is null ? NotFound() : Ok(u);
        }

        [HttpGet("by-email/{email}")]
        public async Task<ActionResult<UserProfile>> GetByEmail([FromRoute] string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return BadRequest("Email required.");
            var emailLower = email.Trim().ToLowerInvariant();
            var u = await _db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.Email.ToLower() == emailLower);
            return u is null ? NotFound() : Ok(u);
        }

        // ---------- Update ----------
        [HttpPut("{id:int}")]
        [Consumes("application/json")]
        public async Task<IActionResult> Update([FromRoute] int id, [FromBody] UpdateUserDto dto)
        {
            var u = await _db.UserProfiles.FirstOrDefaultAsync(x => x.Id == id);
            if (u is null) return NotFound();

            var changed = new List<string>();

            if (!string.IsNullOrWhiteSpace(dto.Email) &&
                !string.Equals(u.Email, dto.Email, StringComparison.OrdinalIgnoreCase))
            {
                var emailLower = dto.Email.Trim().ToLowerInvariant();
                var exists = await _db.UserProfiles.AnyAsync(x => x.Id != id && x.Email.ToLower() == emailLower);
                if (exists) return Conflict("Email already exists.");
                changed.Add($"Email:{u.Email}->{dto.Email.Trim()}");
                u.Email = dto.Email.Trim();
            }

            if (!string.IsNullOrWhiteSpace(dto.Name))
            {
                changed.Add($"Name:{u.Name}->{dto.Name}");
                u.Name = dto.Name;
            }
            if (!string.IsNullOrWhiteSpace(dto.Address))
            {
                changed.Add("Address:updated");
                u.Address = dto.Address;
            }
            if (!string.IsNullOrWhiteSpace(dto.Phone))
            {
                changed.Add("Phone:updated");
                u.Phone = dto.Phone;
            }
            if (!string.IsNullOrWhiteSpace(dto.PictureUrl))
            {
                changed.Add("PictureUrl:updated");
                u.PictureUrl = dto.PictureUrl;
            }
            if (!string.IsNullOrWhiteSpace(dto.PasswordHash))
            {
                changed.Add("Password:reset");
                u.PasswordHash = dto.PasswordHash;
            }
            if (!string.IsNullOrWhiteSpace(dto.Role))
            {
                changed.Add($"Role:{u.Role}->{dto.Role}");
                u.Role = dto.Role!;
            }

            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                changed.Add($"Status:{u.Status}->{dto.Status}");
                u.Status = dto.Status!;
            }
            else if (dto.IsActive.HasValue)
            {
                var newStatus = dto.IsActive.Value ? "Active" : "Deactivated";
                changed.Add($"Status:{u.Status}->{newStatus}");
                u.Status = newStatus;
            }

            await _db.SaveChangesAsync();

            if (changed.Count > 0)
            {
                AddAudit("UserUpdate", "UserProfile", u.Id, CallerId(), string.Join("; ", changed));
                await _db.SaveChangesAsync();
            }

            return NoContent();
        }

        // ---------- Change Password (self-service) ----------
        [HttpPost("{id:int}/change-password")]
        [Consumes("application/json")]
        public async Task<IActionResult> ChangePassword([FromRoute] int id, [FromBody] ChangePasswordDto dto)
        {
            if (dto is null || string.IsNullOrWhiteSpace(dto.OldPassword) || string.IsNullOrWhiteSpace(dto.NewPassword))
                return BadRequest("Old and new passwords are required.");

            if (dto.NewPassword.Length < 6)
                return BadRequest("New password must be at least 6 characters.");

            var user = await _db.UserProfiles.FirstOrDefaultAsync(x => x.Id == id);
            if (user is null) return NotFound("User not found.");

            // Simple caller check using headers (Business tier enforces auth/ownership as well)
            var role = Request.Headers["X-Role"].ToString();
            var callerId = CallerId();
            if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && callerId != user.Id)
                return Forbid();

            var oldOk = PasswordHasher.VerifyFlexible(dto.OldPassword, user.PasswordHash);
            if (!oldOk) return StatusCode(403, "Old password is incorrect.");

            user.PasswordHash = PasswordHasher.IsSha256Hex(user.PasswordHash)
                ? PasswordHasher.Hash(dto.NewPassword)
                : dto.NewPassword;

            await _db.SaveChangesAsync();

            var who = (callerId == user.Id) ? "self" : "admin";
            AddAudit("UserPasswordChanged", "UserProfile", user.Id, callerId, $"by={who}");
            await _db.SaveChangesAsync();

            return NoContent();
        }

        // ---------- Toggle Status (self/admin) ----------
        [HttpPost("{id:int}/status")]
        [Consumes("application/json")]
        public async Task<IActionResult> SetStatus([FromRoute] int id, [FromBody] SetUserStatusDto dto)
        {
            var u = await _db.UserProfiles.FirstOrDefaultAsync(x => x.Id == id);
            if (u is null) return NotFound();

            if (!string.IsNullOrWhiteSpace(dto.Status))
            {
                u.Status = dto.Status!;
            }
            else if (dto.IsActive.HasValue)
            {
                u.Status = dto.IsActive.Value ? "Active" : "Deactivated";
            }
            else
            {
                return BadRequest("Provide Status or IsActive.");
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Action = "UserStatusChanged",
                Entity = "UserProfile",
                EntityId = id,
                PerformedByUserId = dto.PerformedByUserId ?? CallerId(),
                PerformedAt = DateTime.UtcNow,
                Details = $"Status => {u.Status}"
            });

            await _db.SaveChangesAsync();
            return NoContent();
        }

        // Admin compat route your Business calls
        [HttpPost("/api/admin/users/{id:int}/status")]
        [Consumes("application/json")]
        public Task<IActionResult> SetStatusAdminCompat([FromRoute] int id, [FromBody] SetUserStatusDto dto)
            => SetStatus(id, dto);

        // ---------- Delete ----------
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete([FromRoute] int id)
        {
            var u = await _db.UserProfiles.FirstOrDefaultAsync(x => x.Id == id);
            if (u is null) return NotFound();

            AddAudit("UserDelete", "UserProfile", u.Id, CallerId(), $"email={u.Email}");
            _db.UserProfiles.Remove(u);

            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}
