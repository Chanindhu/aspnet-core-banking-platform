using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// HttpClient for server→server calls to Business
builder.Services.AddHttpClient("BankApi", http =>
{
    var baseUrl = builder.Configuration["Api:BaseUrl"];
    if (string.IsNullOrWhiteSpace(baseUrl))
        throw new InvalidOperationException("Api:BaseUrl missing from configuration.");
    http.BaseAddress = new Uri(baseUrl);
    http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
})
// attach bb_auth from Session (or fallback from incoming cookies)
.AddHttpMessageHandler<ForwardAuthCookieHandler>()
// capture bb_auth into Session after /api/auth/login
.AddHttpMessageHandler<CaptureAuthCookieHandler>()
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    // dev cert convenience when Business is https://localhost:5290
    ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
});

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ForwardAuthCookieHandler>();
builder.Services.AddTransient<CaptureAuthCookieHandler>();

builder.Services.AddSession(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(8);
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

// ensure uploads path exists
System.IO.Directory.CreateDirectory(System.IO.Path.Combine(app.Environment.WebRootPath, "uploads", "profile"));

app.UseRouting();

app.UseSession();
app.UseAuthorization();

// Attribute-routed controllers (for /api/* endpoints we added)
app.MapControllers();

// MVC pages
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// quick visibility of effective configs
app.Logger.LogInformation("MVC Api:BaseUrl = {url}", app.Configuration["Api:BaseUrl"]);

app.Run();


// ================== helpers (IN THIS FILE, no new files) ==================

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

        // Prefer the token we saved at login
        string? token = ctx?.Session?.GetString("bb_auth_token");

        // Fallback: if the browser ever sent bb_auth to MVC (unlikely cross-origin)
        if (string.IsNullOrEmpty(token) && ctx is not null &&
            ctx.Request.Cookies.TryGetValue(cookieName, out var v) && !string.IsNullOrEmpty(v))
        {
            token = v;
        }

        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Remove("Cookie");
            request.Headers.TryAddWithoutValidation("Cookie", $"{cookieName}={token}");
        }

        return base.SendAsync(request, ct);
    }
}

public sealed class CaptureAuthCookieHandler : DelegatingHandler
{
    private readonly IHttpContextAccessor _http;
    private readonly IConfiguration _cfg;

    public CaptureAuthCookieHandler(IHttpContextAccessor http, IConfiguration cfg)
    {
        _http = http;
        _cfg = cfg;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var response = await base.SendAsync(request, ct);

        // When MVC posts to Business /api/auth/login and gets 200, capture Set-Cookie: bb_auth=...
        if (request.Method == HttpMethod.Post &&
            request.RequestUri is not null &&
            request.RequestUri.AbsolutePath.EndsWith("/api/auth/login", StringComparison.OrdinalIgnoreCase) &&
            response.IsSuccessStatusCode)
        {
            var cookieName = _cfg["Auth:CookieName"] ?? "bb_auth";
            if (response.Headers.TryGetValues("Set-Cookie", out var setCookies))
            {
                foreach (var sc in setCookies)
                {
                    // naive parse: take first piece before ';'
                    var semi = sc.IndexOf(';');
                    var first = semi >= 0 ? sc[..semi] : sc;
                    var eq = first.IndexOf('=');
                    if (eq > 0)
                    {
                        var name = first[..eq].Trim();
                        var val = first[(eq + 1)..].Trim();
                        if (string.Equals(name, cookieName, StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(val))
                        {
                            _http.HttpContext?.Session?.SetString("bb_auth_token", val);
                            break;
                        }
                    }
                }
            }
        }

        return response;
    }
}
