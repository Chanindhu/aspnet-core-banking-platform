// BankWebMvc/Controllers/Api/ProxyController.cs
using System.Text;
using Microsoft.AspNetCore.Mvc;

namespace BankWebMvc.Controllers.Api
{
    [ApiController]
    [Route("api")]
    public class ProxyController : ControllerBase
    {
        private readonly IHttpClientFactory _http;
        private readonly IHttpContextAccessor _ctx;

        public ProxyController(IHttpClientFactory http, IHttpContextAccessor ctx)
        {
            _http = http;
            _ctx = ctx;
        }

        private HttpClient CreateApiClient()
        {
            var client = _http.CreateClient("BankApi");

            // Inject identity for auditing from MVC session
            var uid = _ctx.HttpContext?.Session.GetInt32("UserId");
            var role = _ctx.HttpContext?.Session.GetString("Role");
            client.DefaultRequestHeaders.Remove("X-UserId");
            client.DefaultRequestHeaders.Remove("X-Role");
            if (uid.HasValue) client.DefaultRequestHeaders.Add("X-UserId", uid.Value.ToString());
            if (!string.IsNullOrWhiteSpace(role)) client.DefaultRequestHeaders.Add("X-Role", role!);

            return client;
        }

        private async Task<IActionResult> ProxyAsync(HttpMethod method, string? slug = null)
        {
            var client = CreateApiClient();

            // Forward to Part A's /api/{slug} + original query string
            slug ??= string.Empty;
            var forwardPath = "api/" + slug.TrimStart('/');
            var forwardUri = forwardPath + (Request.QueryString.HasValue ? Request.QueryString.Value : "");

            using var msg = new HttpRequestMessage(method, forwardUri);

            // Copy body for methods with content
            if (Request.ContentLength.GetValueOrDefault() > 0 &&
                (method == HttpMethod.Post || method == HttpMethod.Put || method.Method == "PATCH" || method == HttpMethod.Delete))
            {
                Request.EnableBuffering();
                using var reader = new StreamReader(Request.Body, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                var body = await reader.ReadToEndAsync();
                Request.Body.Position = 0;

                var contentType = string.IsNullOrWhiteSpace(Request.ContentType) ? "application/json" : Request.ContentType!;
                msg.Content = new StringContent(body, Encoding.UTF8, contentType);
            }

            // Optional: forward Authorization header if you add tokens later
            if (Request.Headers.TryGetValue("Authorization", out var auth))
                msg.Headers.TryAddWithoutValidation("Authorization", (string[])auth);

            var resp = await client.SendAsync(msg);
            var bytes = await resp.Content.ReadAsByteArrayAsync();
            var ct = resp.Content.Headers.ContentType?.ToString() ?? "application/json";

            return new ContentResult
            {
                StatusCode = (int)resp.StatusCode,
                ContentType = ct,
                Content = Encoding.UTF8.GetString(bytes)
            };
        }

        [HttpGet("{**slug}")] public Task<IActionResult> Get(string? slug) => ProxyAsync(HttpMethod.Get, slug);
        [HttpPost("{**slug}")] public Task<IActionResult> Post(string? slug) => ProxyAsync(HttpMethod.Post, slug);
        [HttpPut("{**slug}")] public Task<IActionResult> Put(string? slug) => ProxyAsync(HttpMethod.Put, slug);
        [HttpDelete("{**slug}")] public Task<IActionResult> Delete(string? slug) => ProxyAsync(HttpMethod.Delete, slug);
        [HttpPatch("{**slug}")] public Task<IActionResult> Patch(string? slug) => ProxyAsync(new HttpMethod("PATCH"), slug);
    }
}
