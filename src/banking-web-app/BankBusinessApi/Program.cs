using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc;
using BankBusinessApi.Services;
using BankBusinessApi.Security;
using AspNetSameSiteMode = Microsoft.AspNetCore.Http.SameSiteMode;

var builder = WebApplication.CreateBuilder(args);

// ---------- Controllers + JSON ----------
builder.Services.AddControllers()
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        o.JsonSerializerOptions.WriteIndented = false;
    });

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// ---------- Cookie auth ----------
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = builder.Configuration["Auth:CookieName"] ?? "bb_auth";
        o.Cookie.SameSite = AspNetSameSiteMode.Lax;          // 🔐 safer default
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;   // HTTPS only
        o.SlidingExpiration = true;

        // API semantics (no redirects)
        o.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = (int)HttpStatusCode.Forbidden;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = (int)HttpStatusCode.Unauthorized;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization(Policies.Configure);

// ---------- Data API clients ----------
builder.Services.Configure<DataApiOptions>(builder.Configuration.GetSection("DataApi"));

builder.Services.AddHttpClient<DataApiClient>((sp, client) =>
{
    var opt = sp.GetRequiredService<IOptions<DataApiOptions>>().Value;
    if (string.IsNullOrWhiteSpace(opt.BaseUrl))
        throw new InvalidOperationException("DataApi:BaseUrl missing");

    client.BaseAddress = new Uri(opt.BaseUrl.TrimEnd('/'));

    var header = string.IsNullOrWhiteSpace(opt.Header) ? "X-Internal-Api-Key" : opt.Header;
    if (!string.IsNullOrWhiteSpace(opt.ApiKey))
    {
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, opt.ApiKey);
    }
    if (!client.DefaultRequestHeaders.Contains(HeaderNames.Accept))
        client.DefaultRequestHeaders.TryAddWithoutValidation(HeaderNames.Accept, "application/json");
})
.ConfigurePrimaryHttpMessageHandler(sp =>
{
    var env = sp.GetRequiredService<IHostEnvironment>();
    var h = new HttpClientHandler();
    if (env.IsDevelopment())
        h.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
    return h;
});

// named client for POST/PUT JSON
builder.Services.AddHttpClient("DataApiRaw", (sp, client) =>
{
    var opt = sp.GetRequiredService<IOptions<DataApiOptions>>().Value;
    client.BaseAddress = new Uri(opt.BaseUrl.TrimEnd('/'));

    var header = string.IsNullOrWhiteSpace(opt.Header) ? "X-Internal-Api-Key" : opt.Header;
    if (!string.IsNullOrWhiteSpace(opt.ApiKey))
    {
        client.DefaultRequestHeaders.Remove(header);
        client.DefaultRequestHeaders.Add(header, opt.ApiKey);
    }
    client.DefaultRequestHeaders.TryAddWithoutValidation(HeaderNames.Accept, "application/json");
})
.ConfigurePrimaryHttpMessageHandler(sp =>
{
    var env = sp.GetRequiredService<IHostEnvironment>();
    var h = new HttpClientHandler();
    if (env.IsDevelopment())
        h.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
    return h;
});

builder.Services.AddSingleton<AuthCookie>();
builder.Services.AddScoped<OwnershipService>();

// ---------- CORS (dev) ----------
const string DevCors = "DevCors";
builder.Services.AddCors(opts =>
{
    opts.AddPolicy(DevCors, p => p
        .WithOrigins("https://localhost:7212", "http://localhost:5283")
        .AllowAnyHeader().AllowAnyMethod().AllowCredentials());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
app.UseCors(DevCors);
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

// ================= helpers =================
static int? GetUserId(ClaimsPrincipal user)
{
    string? val =
        user.FindFirstValue(ClaimTypes.NameIdentifier) ??
        user.FindFirstValue("uid") ??
        user.FindFirstValue("userId") ??
        user.FindFirstValue("id") ??
        user.FindFirstValue("sub");
    return int.TryParse(val, out var id) ? id : null;
}
static string? GetEmail(ClaimsPrincipal user)
    => user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email");

static bool IsAdmin(ClaimsPrincipal user)
{
    var r = user.FindFirstValue(ClaimTypes.Role) ?? user.FindFirstValue("role");
    return string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase) || user.IsInRole("Admin");
}
static async Task Proxy(HttpContext ctx, HttpResponseMessage upstream)
{
    ctx.Response.StatusCode = (int)upstream.StatusCode;
    ctx.Response.ContentType = upstream.Content.Headers.ContentType?.ToString() ?? "application/json";
    await upstream.Content.CopyToAsync(ctx.Response.Body);
}

static async Task<bool> EmailMatchesAsync(HttpContext ctx, DataApiClient data, int id, string email)
{
    var res = await data.ForwardAsync(ctx.Request, $"/api/users/{id}");
    if (!res.IsSuccessStatusCode) return false;

    using var stream = await res.Content.ReadAsStreamAsync();
    using var doc = await JsonDocument.ParseAsync(stream);
    if (!doc.RootElement.TryGetProperty("email", out var e)) return false;
    return string.Equals(e.GetString() ?? "", email, StringComparison.OrdinalIgnoreCase);
}

static async Task<HttpResponseMessage> ForwardJsonAsync(
    HttpContext ctx,
    IHttpClientFactory factory,
    string path,
    HttpMethod method)
{
    string json;
    using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true))
    {
        json = await reader.ReadToEndAsync();
    }
    if (string.IsNullOrWhiteSpace(json)) json = "{}";

    var req = new HttpRequestMessage(method, path)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    if (ctx.Request.Headers.TryGetValue("X-UserId", out var uid))
        req.Headers.TryAddWithoutValidation("X-UserId", uid.ToString());
    if (ctx.Request.Headers.TryGetValue("X-Role", out var role))
        req.Headers.TryAddWithoutValidation("X-Role", role.ToString());

    var client = factory.CreateClient("DataApiRaw");
    return await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
}

// ===== avatar helpers =====
static string EnsureUploadDir(IWebHostEnvironment env)
{
    var root = env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    var dir = Path.Combine(root, "uploads", "profile");
    Directory.CreateDirectory(dir);
    return dir;
}
static string SafeFileName(string original)
{
    var ext = Path.GetExtension(original);
    if (string.IsNullOrWhiteSpace(ext)) ext = ".png";
    return $"{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
}

#pragma warning disable 8321 // local function is declared but never used
static async Task<string> SaveAvatarAsync(HttpContext ctx, IFormFile file)
{
    var env = ctx.RequestServices.GetRequiredService<IWebHostEnvironment>();
    var dir = EnsureUploadDir(env);
    var name = SafeFileName(file.FileName);
    var full = Path.Combine(dir, name);
    using (var fs = System.IO.File.Create(full))
        await file.CopyToAsync(fs);
    return "/uploads/profile/" + name; // relative
}
static HttpClient RawDataClient(HttpContext ctx)
{
    var f = ctx.RequestServices.GetRequiredService<IHttpClientFactory>();
    return f.CreateClient("DataApiRaw");
}
#pragma warning restore 8321

// ensure default avatar exists once at startup
{
    var env = app.Services.GetRequiredService<IWebHostEnvironment>();
    var root = env.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
    var upDir = Path.Combine(root, "uploads", "profile");
    Directory.CreateDirectory(upDir);
    var srcDef = Path.Combine(root, "images", "default-user.png");
    var dstDef = Path.Combine(upDir, "default-user.png");
    if (System.IO.File.Exists(srcDef) && !System.IO.File.Exists(dstDef))
        System.IO.File.Copy(srcDef, dstDef);
}

// -------- ADMIN list/search --------
app.MapGet("/api/admin/users", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/users");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/admin/users/search", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/users/search");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/users", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/users");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

// -------- OWNER or ADMIN: user profile --------
app.MapGet("/api/users/{id:int}", async (HttpContext ctx, int id, DataApiClient data) =>
{
    var admin = IsAdmin(ctx.User);
    var uid = GetUserId(ctx.User);

    if (!admin)
    {
        if (uid.HasValue && uid.Value == id)
        {
            var upstream = await data.ForwardAsync(ctx.Request, $"/api/users/{id}");
            await Proxy(ctx, upstream);
            return;
        }
        var email = GetEmail(ctx.User);
        if (string.IsNullOrWhiteSpace(email) || !await EmailMatchesAsync(ctx, data, id, email))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    var ok = await data.ForwardAsync(ctx.Request, $"/api/users/{id}");
    await Proxy(ctx, ok);
}).RequireAuthorization();

// -------- Create/Update users (JSON) --------
app.MapPost("/api/users", async (HttpContext ctx, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, "/api/users", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapPut("/api/users/{id:int}", async (HttpContext ctx, int id, IHttpClientFactory f) =>
{
    var admin = IsAdmin(ctx.User);
    var uid = GetUserId(ctx.User);
    if (!admin && !(uid.HasValue && uid.Value == id))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    var upstream = await ForwardJsonAsync(ctx, f, $"/api/users/{id}", HttpMethod.Put);
    await Proxy(ctx, upstream);
}).RequireAuthorization();

// -------- Admin actions on users (JSON) --------
app.MapPost("/api/admin/users/{id:int}/status", async (HttpContext ctx, int id, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, $"/api/admin/users/{id}/status", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapPost("/api/admin/users/{id:int}/reset-password", async (HttpContext ctx, int id, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, $"/api/admin/users/{id}/reset-password", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapPost("/api/users/{id:int}/reset-password", async (HttpContext ctx, int id, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, $"/api/users/{id}/reset-password", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

// -------- Self-service change password (MVC Settings page) --------
app.MapPost("/api/users/{id:int}/change-password", async (HttpContext ctx, int id, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, $"/api/users/{id}/change-password", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization();

// -------- Accounts (GET pass-through, POST JSON) --------
app.MapGet("/api/accounts/by-user/{userId:int}", async (HttpContext ctx, int userId, DataApiClient data) =>
{
    if (!IsAdmin(ctx.User))
    {
        var uid = GetUserId(ctx.User);
        if (!(uid.HasValue && uid.Value == userId))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }
    var upstream = await data.ForwardAsync(ctx.Request, $"/api/accounts/by-user/{userId}");
    await Proxy(ctx, upstream);
}).RequireAuthorization();

app.MapGet("/api/accounts/suggest-number", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/accounts/suggest-number");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/accounts/by-number/{accountNumber}", async (HttpContext ctx, string accountNumber, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, $"/api/accounts/{Uri.EscapeDataString(accountNumber)}");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/accounts/search", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/accounts/search");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/accounts", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/accounts");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/accounts/{accountNumber}", async (HttpContext ctx, string accountNumber, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, $"/api/accounts/{Uri.EscapeDataString(accountNumber)}");
    await Proxy(ctx, upstream);
}).RequireAuthorization();

/* >>> ADDED: forward PUT for freeze/unfreeze <<< */
app.MapPut("/api/accounts/{accountNumber}", async (HttpContext ctx, string accountNumber, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f,
        $"/api/accounts/{Uri.EscapeDataString(accountNumber)}",
        HttpMethod.Put);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

/* >>> ADDED: forward DELETE (your UI uses this for “Delete Selected”) <<< */
app.MapDelete("/api/accounts/{accountNumber}", async (HttpContext ctx, string accountNumber, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, $"/api/accounts/{Uri.EscapeDataString(accountNumber)}");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/accounts/{accountNumber}/balance", async (HttpContext ctx, string accountNumber, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, $"/api/accounts/{Uri.EscapeDataString(accountNumber)}/balance");
    await Proxy(ctx, upstream);
}).RequireAuthorization();

app.MapPost("/api/accounts", async (HttpContext ctx, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, "/api/accounts", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapPost("/api/admin/accounts/{accountNumber}/status", async (HttpContext ctx, string accountNumber, IHttpClientFactory f) =>
{
    var upstream = await ForwardJsonAsync(ctx, f, $"/api/admin/accounts/{Uri.EscapeDataString(accountNumber)}/status", HttpMethod.Post);
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

// -------- Transactions --------
app.MapGet("/api/transactions", async (HttpContext ctx, DataApiClient data) =>
{
    var isAdmin = IsAdmin(ctx.User);
    var uid = GetUserId(ctx.User);
    if (!uid.HasValue) { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }

    if (isAdmin)
    {
        var upstreamAdmin = await data.ForwardAsync(ctx.Request, "/api/transactions");
        await Proxy(ctx, upstreamAdmin);
        return;
    }

    var allowedKeys = new[] { "from", "to", "page", "pageSize", "sort", "type", "accountNumber" };
    var q = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
    {
        ["userId"] = uid.Value.ToString()
    };
    foreach (var k in allowedKeys)
        if (ctx.Request.Query.TryGetValue(k, out StringValues v) && !StringValues.IsNullOrEmpty(v))
            q[k] = v.ToString();

    var qs = QueryString.Create(q);
    var upstreamUser = await data.ForwardAsync(ctx.Request, "/api/transactions" + qs);
    await Proxy(ctx, upstreamUser);
}).RequireAuthorization();

// ✅ NEW: Atomic transfer — own the FROM account; TO can be anyone
app.MapPost("/api/transactions/transfer", async (HttpContext ctx, IHttpClientFactory f, DataApiClient data) =>
{
    var uid = GetUserId(ctx.User);
    var admin = IsAdmin(ctx.User);
    if (!uid.HasValue && !admin) { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return; }

    // Read JSON body once
    string json;
    using (var reader = new StreamReader(ctx.Request.Body, Encoding.UTF8, leaveOpen: true))
    {
        json = await reader.ReadToEndAsync();
    }
    if (string.IsNullOrWhiteSpace(json)) json = "{}";

    var doc = JsonDocument.Parse(json);
    string? fromNo = doc.RootElement.TryGetProperty("fromAccountNumber", out var fNo) ? fNo.GetString() : null;
    string? toNo = doc.RootElement.TryGetProperty("toAccountNumber", out var tNo) ? tNo.GetString() : null;

    if (string.IsNullOrWhiteSpace(fromNo) || string.IsNullOrWhiteSpace(toNo))
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        await ctx.Response.WriteAsync("Both account numbers are required.");
        return;
    }

    // Check ownership of FROM (unless admin)
    var fromSummary = await data.GetJsonAsync<AccountSummary>($"/api/accounts/{Uri.EscapeDataString(fromNo)}/summary");
    if (fromSummary is null)
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        await ctx.Response.WriteAsync("Source account not found.");
        return;
    }
    if (!admin && fromSummary.UserId != uid!.Value)
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        await ctx.Response.WriteAsync("You can only send from an account you own.");
        return;
    }

    // Ensure TO exists (fail fast for UX)
    var toSummary = await data.GetJsonAsync<AccountSummary>($"/api/accounts/{Uri.EscapeDataString(toNo)}/summary");
    if (toSummary is null)
    {
        ctx.Response.StatusCode = StatusCodes.Status404NotFound;
        await ctx.Response.WriteAsync("Destination account not found.");
        return;
    }

    // Forward to Data API (atomic)
    var req = new HttpRequestMessage(HttpMethod.Post, "/api/transactions/transfer")
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
    var client = f.CreateClient("DataApiRaw");
    var upstream = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ctx.RequestAborted);
    await Proxy(ctx, upstream);
}).RequireAuthorization();

app.MapGet("/api/audit", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/audit");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapGet("/api/logs", async (HttpContext ctx, DataApiClient data) =>
{
    var upstream = await data.ForwardAsync(ctx.Request, "/api/logs");
    await Proxy(ctx, upstream);
}).RequireAuthorization(p => p.RequireRole("Admin"));

app.MapControllers();

app.Logger.LogInformation("Business listening. DataApi:BaseUrl = {url}", app.Configuration["DataApi:BaseUrl"]);
app.Run();

public sealed record AccountSummary(int Id, int UserId, string AccountNumber, decimal Balance, string? Status);
