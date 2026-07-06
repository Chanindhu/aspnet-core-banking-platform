using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using BankBusinessApi.Services;

namespace BankBusinessApi.Controllers;

[ApiController]
public class UploadsController : ControllerBase
{
    private readonly DataApiClient _data;

    public UploadsController(DataApiClient data) => _data = data;

    // Public read paths. Browser hits Business, never Data.
    [HttpGet("uploads/{*path}")]
    [HttpGet("api/uploads/{*path}")]
    [ResponseCache(Duration = 3600, Location = ResponseCacheLocation.Any, NoStore = false)]
    public async Task<IActionResult> Get([FromRoute] string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return NotFound();

        // Try to stream from Data first
        using var resp = await _data.GetRawAsync("/uploads/" + path);

        if (resp.StatusCode == HttpStatusCode.NotFound)
        {
            // Fallback: serve built-in default PNG from Business
            Response.StatusCode = StatusCodes.Status200OK;
            Response.Headers[HeaderNames.ContentType] = "image/png";
            Response.Headers[HeaderNames.CacheControl] = "public, max-age=3600";
            var bytes = DefaultAvatarPng.Value;
            await Response.Body.WriteAsync(bytes, 0, bytes.Length);
            return new EmptyResult();
        }

        // Forward anything else (200s, 304s, etc.) as-is
        Response.StatusCode = (int)resp.StatusCode;
        foreach (var h in resp.Headers)
            Response.Headers[h.Key] = h.Value.ToArray();
        foreach (var h in resp.Content.Headers)
            Response.Headers[h.Key] = h.Value.ToArray();
        Response.Headers.Remove("transfer-encoding");
        await resp.Content.CopyToAsync(Response.Body);

        return new EmptyResult();
    }

    // Lazy-load the embedded PNG only once
    private static readonly Lazy<byte[]> DefaultAvatarPng = new(() =>
    {
        // Try to load your embedded resource first (recommended).
        // 1) Add a file at: BankBusinessApi/Assets/default-user.png
        // 2) Set its Build Action to: Embedded resource
        // 3) Ensure the resource name below matches your assembly + folder path.
        var asm = typeof(UploadsController).Assembly;
        var name = asm.GetManifestResourceNames()
                      .FirstOrDefault(n => n.EndsWith("Assets.default-user.png",
                                           StringComparison.OrdinalIgnoreCase));
        if (name is not null)
        {
            using var s = asm.GetManifestResourceStream(name)!;
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            return ms.ToArray();
        }

        // Fallback: 1x1 transparent PNG (keeps the app working even if you forgot the asset)
        return Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR4nGMAAQAABQABDQottAAAAABJRU5ErkJggg==");
    });
}
