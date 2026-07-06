using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using System.Net.Http;

namespace BankWebMvc.Infrastructure
{
    /// <summary>
    /// Adds the Business auth cookie (bb_auth) to outgoing HttpClient calls.
    /// Reads it from MVC Session (preferred) or, if present, from the incoming request cookies.
    /// </summary>
    public sealed class ForwardAuthCookieHandler : DelegatingHandler
    {
        private readonly IHttpContextAccessor _http;
        private readonly IConfiguration _cfg;

        public ForwardAuthCookieHandler(IHttpContextAccessor http, IConfiguration cfg)
        {
            _http = http;
            _cfg = cfg;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var ctx = _http.HttpContext;
            var cookieName = _cfg["Auth:CookieName"] ?? "bb_auth";

            // 1) Prefer the token we saved at login time
            string? token = ctx?.Session?.GetString("bb_auth_token");

            // 2) Fallback: if the browser ever sent bb_auth to MVC (unlikely cross-origin), use it
            if (string.IsNullOrEmpty(token))
            {
                if (ctx != null && ctx.Request.Cookies.TryGetValue(cookieName, out var v) && !string.IsNullOrEmpty(v))
                    token = v;
            }

            if (!string.IsNullOrEmpty(token))
            {
                // overwrite Cookie header
                request.Headers.Remove("Cookie");
                request.Headers.TryAddWithoutValidation("Cookie", $"{cookieName}={token}");
            }

            return base.SendAsync(request, ct);
        }
    }
}
