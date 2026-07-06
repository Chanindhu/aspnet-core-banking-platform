using System.Text.RegularExpressions;
using BankWebApi.Data;
using BankWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers;

[ApiController]
[Route("api")]
public class UserPhotoController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly string _defaultPic; // can be absolute (MVC) or relative

    private static readonly string[] Allowed = new[] { "image/png", "image/jpeg", "image/webp" };
    private const long MaxBytes = 2 * 1024 * 1024; // 2MB
    private static readonly Regex LocalUploadRegex = new(@"^/uploads/profile/\d+/", RegexOptions.IgnoreCase);
    private const string DefaultRel = "/images/default-user.png"; // fallback if config missing

    public UserPhotoController(AppDbContext db, IWebHostEnvironment env, IConfiguration config)
    {
        _db = db;
        _env = env;
        _defaultPic = (config["Defaults:AvatarUrl"] ?? DefaultRel).Trim();
    }

    private static bool IsAbsolute(string? url)
        => !string.IsNullOrWhiteSpace(url) && Uri.TryCreate(url, UriKind.Absolute, out _);

    private string MakeAbsolute(string url)
        => IsAbsolute(url) ? url : $"{Request.Scheme}://{Request.Host}{url}";

    private string WebRoot()
        => _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");

    // POST /api/users/{id}/photo (also admin alias)
    [HttpPost("users/{id:int}/photo")]
    [HttpPost("admin/users/{id:int}/photo")]
    public async Task<IActionResult> Upload(int id, IFormFile? file)
    {
        if (file is null || file.Length == 0) return BadRequest("No file.");
        if (file.Length > MaxBytes) return BadRequest("File too large (max 2MB).");
        if (!Allowed.Contains(file.ContentType)) return BadRequest("Only PNG, JPEG, WEBP allowed.");

        var user = await _db.UserProfiles.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound("User not found.");

        var root = WebRoot();
        var userFolderRel = $"/uploads/profile/{id}/";
        var userFolderAbs = Path.Combine(root, "uploads", "profile", id.ToString());
        Directory.CreateDirectory(userFolderAbs);

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext))
            ext = file.ContentType switch
            {
                "image/png" => ".png",
                "image/webp" => ".webp",
                _ => ".jpg"
            };

        var fileName = $"{Guid.NewGuid():N}{ext}";
        var absPath = Path.Combine(userFolderAbs, fileName);
        await using (var stream = System.IO.File.Create(absPath))
        {
            await file.CopyToAsync(stream);
        }

        // delete previous local upload to avoid orphaned files
        if (!string.IsNullOrWhiteSpace(user.PictureUrl) && LocalUploadRegex.IsMatch(user.PictureUrl))
        {
            var prevAbs = Path.Combine(root, user.PictureUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (System.IO.File.Exists(prevAbs))
                System.IO.File.Delete(prevAbs);
        }

        var relUrl = userFolderRel + fileName;        // relative (served by API)
        user.PictureUrl = relUrl;

        _db.AuditLogs.Add(new AuditLog
        {
            Action = "UploadProfilePhoto",
            Entity = "UserProfile",
            EntityId = user.Id,
            Details = $"Updated photo => {relUrl}",
            PerformedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        return Ok(new { pictureUrl = MakeAbsolute(relUrl), relativeUrl = relUrl });
    }

    // DELETE /api/users/{id}/photo (also admin alias)
    [HttpDelete("users/{id:int}/photo")]
    [HttpDelete("admin/users/{id:int}/photo")]
    public async Task<IActionResult> Reset(int id)
    {
        var user = await _db.UserProfiles.FirstOrDefaultAsync(u => u.Id == id);
        if (user is null) return NotFound("User not found.");

        // delete previous local upload if any
        if (!string.IsNullOrWhiteSpace(user.PictureUrl) && LocalUploadRegex.IsMatch(user.PictureUrl))
        {
            var prevAbs = Path.Combine(WebRoot(), user.PictureUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            if (System.IO.File.Exists(prevAbs))
                System.IO.File.Delete(prevAbs);
        }

        // Use the configured default (absolute MVC URL or relative path)
        user.PictureUrl = _defaultPic;

        _db.AuditLogs.Add(new AuditLog
        {
            Action = "ResetProfilePhoto",
            Entity = "UserProfile",
            EntityId = user.Id,
            Details = "Reset to default",
            PerformedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        // If config is absolute (MVC), return as-is; if relative, make it absolute to this API
        var absolute = MakeAbsolute(_defaultPic);
        return Ok(new { pictureUrl = absolute, relativeUrl = _defaultPic });
    }
}
