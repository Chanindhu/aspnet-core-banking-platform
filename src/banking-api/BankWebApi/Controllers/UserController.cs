using BankWebApi.Data;
using BankWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class UsersController : ControllerBase
    {
        private readonly AppDbContext _db;
        public UsersController(AppDbContext db) { _db = db; }

        public record CreateUserDto(string Name, string Email, string? Address, string? Phone, string? PictureUrl, string PasswordHash);
        public record UpdateUserDto(string Name, string Email, string? Address, string? Phone, string? PictureUrl, string PasswordHash);

        // ---------- Create ----------
        [HttpPost]
        public async Task<ActionResult<UserProfile>> Create(CreateUserDto dto)
        {
            if (await _db.UserProfiles.AnyAsync(u => u.Email == dto.Email))
                return Conflict("Email already exists.");

            var user = new UserProfile
            {
                Name = dto.Name,
                Email = dto.Email,
                Address = dto.Address,
                Phone = dto.Phone,
                PictureUrl = dto.PictureUrl,
                PasswordHash = dto.PasswordHash
            };

            _db.UserProfiles.Add(user);
            await _db.SaveChangesAsync();
            return CreatedAtAction(nameof(GetById), new { id = user.Id }, user);
        }

        // ---------- Retrieve by ID ----------
        [HttpGet("{id:int}")]
        public async Task<ActionResult<UserProfile>> GetById(int id)
        {
            var user = await _db.UserProfiles.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == id);
            return user is null ? NotFound() : user;
        }

        // ---------- Retrieve by email ----------
        // GET /api/users/by-email?email=someone@example.com
        [HttpGet("by-email")]
        public async Task<ActionResult<UserProfile>> GetByEmail([FromQuery] string email)
        {
            if (string.IsNullOrWhiteSpace(email)) return BadRequest("email is required.");
            var user = await _db.UserProfiles.AsNoTracking()
                .FirstOrDefaultAsync(u => u.Email == email);
            return user is null ? NotFound() : user;
        }

        // ---------- List / search by name (optional helper) ----------
        // GET /api/users?name=ada
        [HttpGet]
        public async Task<ActionResult<IEnumerable<UserProfile>>> Search([FromQuery] string? name)
        {
            IQueryable<UserProfile> q = _db.UserProfiles.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(name))
                q = q.Where(u => u.Name.Contains(name));

            var results = await q.OrderBy(u => u.Id).ToListAsync();
            return Ok(results);
        }

        // ---------- NEW: Get a user's accounts ----------
        // GET /api/users/{id}/accounts
        [HttpGet("{id:int}/accounts")]
        public async Task<ActionResult<IEnumerable<Account>>> GetUserAccounts(int id)
        {
            var userExists = await _db.UserProfiles.AsNoTracking()
                .AnyAsync(u => u.Id == id);
            if (!userExists) return NotFound();

            var accounts = await _db.Accounts.AsNoTracking()
                .Where(a => a.UserId == id)
                .OrderBy(a => a.Id)
                .ToListAsync();

            return Ok(accounts);
        }

        // ---------- Update ----------
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, UpdateUserDto dto)
        {
            var user = await _db.UserProfiles.FindAsync(id);
            if (user is null) return NotFound();

            if (!string.Equals(user.Email, dto.Email, StringComparison.OrdinalIgnoreCase) &&
                await _db.UserProfiles.AnyAsync(u => u.Email == dto.Email))
                return Conflict("Email already exists.");

            user.Name = dto.Name;
            user.Email = dto.Email;
            user.Address = dto.Address;
            user.Phone = dto.Phone;
            user.PictureUrl = dto.PictureUrl;
            user.PasswordHash = dto.PasswordHash;

            await _db.SaveChangesAsync();
            return NoContent();
        }

        // ---------- Delete ----------
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var user = await _db.UserProfiles.FindAsync(id);
            if (user is null) return NotFound();

            _db.UserProfiles.Remove(user);
            await _db.SaveChangesAsync();
            return NoContent();
        }
    }
}
