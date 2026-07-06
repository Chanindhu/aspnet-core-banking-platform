using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;

namespace BankBusinessApi.Controllers
{
    [ApiController]
    [Route("api")]
    [ApiExplorerSettings(IgnoreApi = true)] // <-- avoid Swagger generation for these endpoints
    public class FilesController : ControllerBase
    {
        // POST /api/users/{id}/photo  (multipart/form-data; form field name "file")
        [HttpPost("users/{id:int}/photo")]
        [RequestSizeLimit(6_000_000)]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UploadUserPhoto([FromRoute] int id, IFormFile file)
        {
            if (file == null || file.Length == 0) return BadRequest("No file uploaded.");

            var allowed = new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp" };
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!allowed.Contains(ext)) return BadRequest("Unsupported file type.");

            var root = Directory.GetCurrentDirectory();
            var dir = Path.Combine(root, "wwwroot", "uploads", "profile");
            Directory.CreateDirectory(dir);

            var name = $"u{id}_{Guid.NewGuid():N}{ext}";
            var full = Path.Combine(dir, name);
            await using (var fs = System.IO.File.Create(full))
            {
                await file.CopyToAsync(fs);
            }

            var relative = "/uploads/profile/" + name;
            var absolute = $"{Request.Scheme}://{Request.Host}{relative}";

            // We only return URLs. (Persisting to Data happens from the page JS after this call.)
            return Ok(new { relativeUrl = relative, pictureUrl = absolute });
        }

        // DELETE /api/users/{id}/photo  (returns the default avatar URL)
        [HttpDelete("users/{id:int}/photo")]
        public IActionResult ResetUserPhoto([FromRoute] int id)
        {
            var relative = "/uploads/profile/default-user.png";
            var absolute = $"{Request.Scheme}://{Request.Host}{relative}";
            return Ok(new { relativeUrl = relative, pictureUrl = absolute });
        }

        // (Optional legacy alias if you had one)
        [HttpPost("files/avatar")]
        [RequestSizeLimit(6_000_000)]
        [Consumes("multipart/form-data")]
        public Task<IActionResult> UploadAvatar([FromForm] IFormFile file)
            => UploadUserPhoto(0, file); // store as u0_*; caller will still get URLs back
    }
}
