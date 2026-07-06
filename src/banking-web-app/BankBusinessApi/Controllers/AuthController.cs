using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BankBusinessApi.Services;

namespace BankBusinessApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly DataApiClient _data;
    private readonly AuthCookie _auth;

    public AuthController(DataApiClient data, AuthCookie auth)
    {
        _data = data;
        _auth = auth;
    }

    public sealed record LoginDto(string Email, string Password);

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Email) || string.IsNullOrWhiteSpace(dto.Password))
            return BadRequest("Email and password required.");

        // Ask Data tier for the user document (so we can verify the password here)
        var raw = await _data.GetUserByEmailRawAsync(dto.Email);

        if (raw.StatusCode == HttpStatusCode.Unauthorized)
            return Problem("Data tier rejected our internal API key. Check Business → Data configuration.", statusCode: 502);

        if (raw.StatusCode == HttpStatusCode.NotFound)
            return Unauthorized("Invalid credentials.");

        if (!raw.IsSuccessStatusCode)
        {
            var body = await raw.Content.ReadAsStringAsync();
            return Problem($"Data tier error {(int)raw.StatusCode} {raw.ReasonPhrase}. {Trim(body)}", statusCode: 502);
        }

        JsonObject? user = await raw.Content.ReadFromJsonAsync<JsonObject>();
        if (user is null) return Problem("Upstream returned empty user payload.", statusCode: 502);

        string? name = user["name"]?.ToString();
        string? email = user["email"]?.ToString();
        string role = user["role"]?.ToString() ?? "User";
        if (!int.TryParse(user["id"]?.ToString(), out var id))
            return Problem("User id missing/invalid from Data tier.", statusCode: 502);

        string? storedHash = user["passwordHash"]?.ToString();

        // Compute SHA256 of incoming password
        using var sha = SHA256.Create();
        var incomingHash = Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(dto.Password))).ToLowerInvariant();

        // Accept either a real SHA-256 hex or a plain-text password in the seed/DB
        bool LooksLikeSha256(string? s) =>
            !string.IsNullOrWhiteSpace(s) && s.Length == 64 && Regex.IsMatch(s, "^[0-9a-fA-F]{64}$");

        bool passwordOk = LooksLikeSha256(storedHash)
            ? string.Equals(storedHash, incomingHash, StringComparison.OrdinalIgnoreCase) // stored is SHA-256
            : string.Equals(dto.Password, storedHash, StringComparison.Ordinal);          // stored is plain

        if (!passwordOk)
            return Unauthorized("Invalid credentials.");

        await _auth.SignInAsync(HttpContext, id, role, name ?? $"user:{id}", email ?? "");
        return Ok(new { id, name, email, role });
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await _auth.SignOutAsync(HttpContext);
        return Ok(new { ok = true });
    }

    [HttpGet("me")]
    public IActionResult Me()
    {
        var id = AuthCookie.CurrentUserId(HttpContext);
        var role = User.IsInRole("Admin") ? "Admin" : "User";
        return id is null ? Unauthorized() : Ok(new { id, role, name = User.Identity?.Name ?? "" });
    }

    private static string Trim(string? s, int max = 300)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("\r", "").Replace("\n", " ");
        return s.Length <= max ? s : s[..max] + " …";
    }
}
