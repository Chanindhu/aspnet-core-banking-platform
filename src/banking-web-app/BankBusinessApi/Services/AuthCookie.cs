using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BankBusinessApi.Services;

public class AuthCookie
{
    private readonly string _cookieName;
    private readonly byte[] _secret;

    public AuthCookie(IConfiguration cfg, IHostEnvironment env, ILogger<AuthCookie> logger)
    {
        _cookieName = cfg["Auth:CookieName"] ?? "bb_auth";

        var secretFromConfig = cfg["Auth:HmacSecret"];
        if (string.IsNullOrWhiteSpace(secretFromConfig))
        {
            if (env.IsDevelopment())
            {
                // Ephemeral per-process secret so dev doesn’t crash;
                // sessions will be invalid after each restart.
                secretFromConfig = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
                logger.LogWarning("Auth:HmacSecret missing; using an ephemeral dev secret. " +
                                  "Add Auth:HmacSecret to appsettings.Development.json to persist sessions across restarts.");
            }
            else
            {
                throw new InvalidOperationException("Auth:HmacSecret missing");
            }
        }

        _secret = Encoding.UTF8.GetBytes(secretFromConfig);
    }

    public async Task SignInAsync(HttpContext ctx, int userId, string role, string name, string email)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, userId.ToString()),
            new(ClaimTypes.Name, string.IsNullOrWhiteSpace(name) ? $"user:{userId}" : name),
            new(ClaimTypes.Email, email ?? string.Empty),
            new(ClaimTypes.Role, string.IsNullOrWhiteSpace(role) ? "User" : role)
        };

        var id = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(id));
    }

    public Task SignOutAsync(HttpContext ctx)
        => ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

    public static int? CurrentUserId(HttpContext ctx)
        => int.TryParse(ctx.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool IsAdmin(HttpContext ctx)
        => ctx.User.IsInRole("Admin");
}
