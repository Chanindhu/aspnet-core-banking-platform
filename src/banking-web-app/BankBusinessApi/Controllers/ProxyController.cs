using Microsoft.AspNetCore.Mvc;
using BankBusinessApi.Services;

namespace BankBusinessApi.Controllers;

[ApiController]
[Route("api/{**slug}")]
public class ProxyController : ControllerBase
{
    private readonly DataApiClient _data;
    private readonly OwnershipService _own;

    public ProxyController(DataApiClient data, OwnershipService own)
    {
        _data = data;
        _own = own;
    }

    [HttpGet] public Task<IActionResult> Get([FromRoute] string? slug) => HandleAsync(HttpMethod.Get, slug);
    [HttpPost] public Task<IActionResult> Post([FromRoute] string? slug) => HandleAsync(HttpMethod.Post, slug);
    [HttpPut] public Task<IActionResult> Put([FromRoute] string? slug) => HandleAsync(HttpMethod.Put, slug);
    [HttpPatch] public Task<IActionResult> Patch([FromRoute] string? slug) => HandleAsync(HttpMethod.Patch, slug);
    [HttpDelete] public Task<IActionResult> Delete([FromRoute] string? slug) => HandleAsync(HttpMethod.Delete, slug);
    [HttpHead] public Task<IActionResult> Head([FromRoute] string? slug) => HandleAsync(HttpMethod.Head, slug);

    private async Task<IActionResult> HandleAsync(HttpMethod method, string? slug)
    {
        slug ??= string.Empty;

        // CSRF: block cross-site on state-changing methods
        if (OwnershipService.IsUnsafeMethod(method) && !OwnershipService.SameOrigin(Request))
            return StatusCode(403);

        // AuthN
        if (!User.Identity?.IsAuthenticated ?? true)
            return Unauthorized();

        // Ownership (non-admin)
        if (await _own.ViolatesUserIsolationAsync(HttpContext, slug))
            return StatusCode(403);

        // Build Data path (always under /api/)
        var path = "/api/" + slug.TrimStart('/');

        // Forward to Data. NOTE: pass HttpRequest, not HttpContext, and do NOT pass HttpMethod here.
        using var resp = await _data.ForwardAsync(Request, path);

        // Copy status + headers back
        Response.StatusCode = (int)resp.StatusCode;
        foreach (var h in resp.Headers)
            Response.Headers[h.Key] = h.Value.ToArray();
        foreach (var h in resp.Content.Headers)
            Response.Headers[h.Key] = h.Value.ToArray();

        // Remove hop-by-hop headers Kestrel will manage
        Response.Headers.Remove("transfer-encoding");
        Response.Headers.Remove("content-length");

        // HEAD has no body; otherwise stream body through
        if (!HttpMethods.IsHead(Request.Method))
            await resp.Content.CopyToAsync(Response.Body);

        return new EmptyResult();
    }
}
