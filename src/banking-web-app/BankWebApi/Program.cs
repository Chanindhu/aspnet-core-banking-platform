using System.IO;
using System.Data;
using BankWebApi.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---- EF Core + SQLite
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite(builder.Configuration.GetConnectionString("Default")
        ?? "Data Source=Data/bank.db"));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// ---- HTTP logging: prints "POST /api/... -> 404/200" (super helpful during dev)
builder.Services.AddHttpLogging(o =>
{
    o.LoggingFields = HttpLoggingFields.RequestMethod
                    | HttpLoggingFields.RequestPath
                    | HttpLoggingFields.ResponseStatusCode;
});

// ---- Swagger + API-key header (for dev testing)
builder.Services.AddSwaggerGen(o =>
{
    o.SwaggerDoc("v1", new OpenApiInfo { Title = "BankWebApi", Version = "v1" });
    o.AddSecurityDefinition("InternalApiKey", new OpenApiSecurityScheme
    {
        Description = "Internal key required by Data tier. Enter the value configured as DataApi:ApiKey.",
        Name = builder.Configuration["DataApi:Header"] ?? "X-Internal-Api-Key",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey
    });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "InternalApiKey" }
            },
            Array.Empty<string>()
        }
    });
});

// ---- (Optional) CORS for dev — not needed once the guard is on
const string DevCors = "DevCors";
builder.Services.AddCors(options =>
{
    options.AddPolicy(DevCors, policy =>
    {
        policy.WithOrigins(
            "https://localhost:7212",
            "http://localhost:5283")
        .AllowAnyHeader()
        .AllowAnyMethod();
    });
});

var app = builder.Build();

// Ensure Data folder exists for SQLite file
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "Data"));

// Static folders (default image + uploads)
var webRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(webRoot);
Directory.CreateDirectory(Path.Combine(webRoot, "images"));
Directory.CreateDirectory(Path.Combine(webRoot, "uploads", "profile"));

// ---- Create/upgrade DB & seed (dev-friendly)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    try
    {
        await db.Database.MigrateAsync();
    }
    catch
    {
        await db.Database.EnsureCreatedAsync();
    }

    await EnsureColumnIfMissingAsync(db, "UserProfiles", "Status", "TEXT NOT NULL DEFAULT 'Active'");
    await EnsureAuditTableIfMissingAsync(db);
    await Seeder.SeedAsync(db);
}

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        // Keep the API key you enter so you don't have to re-authorize every time
        c.ConfigObject.AdditionalItems["persistAuthorization"] = true;
    });
    app.UseCors(DevCors); // before MapControllers()
}

// ---- HTTP logging (place early so 404s on guarded routes are visible)
app.UseHttpLogging();

// ===================== INTERNAL CALL GUARD =====================
var headerName = app.Configuration["DataApi:Header"] ?? "X-Internal-Api-Key";
var internalKey = app.Configuration["DataApi:ApiKey"] ?? "";

app.Use(async (ctx, next) =>
{
    bool allow =
        (app.Environment.IsDevelopment() && ctx.Request.Path.StartsWithSegments("/swagger")) ||
        ctx.Request.Path.StartsWithSegments("/api/debug/health");

    if (allow)
    {
        await next();
        return;
    }

    if (string.IsNullOrWhiteSpace(internalKey) ||
        !ctx.Request.Headers.TryGetValue(headerName, out var got) ||
        !string.Equals(got.ToString(), internalKey, StringComparison.Ordinal))
    {
        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await ctx.Response.WriteAsync("Missing or invalid internal key.");
        return;
    }

    await next();
});
// ===============================================================

app.UseHttpsRedirection();
app.UseStaticFiles();

app.MapControllers();

// Minimal health endpoint
app.MapGet("/api/debug/health", async (AppDbContext db) =>
{
    try
    {
        var users = await db.UserProfiles.CountAsync();
        var audits = await db.AuditLogs.CountAsync();
        return Results.Ok(new { ok = true, users, audits });
    }
    catch (Exception ex)
    {
        return Results.Problem(ex.ToString(), statusCode: 500);
    }
});

app.Logger.LogInformation("Data guard header={hdr}, key set={set}",
    headerName, !string.IsNullOrWhiteSpace(internalKey));

app.Run();


// ----------------- helpers -----------------
static async Task EnsureColumnIfMissingAsync(DbContext db, string table, string column, string sqliteTypeAndConstraints)
{
    var conn = db.Database.GetDbConnection();
    if (conn.State != ConnectionState.Open) await conn.OpenAsync();

    await using var check = conn.CreateCommand();
    check.CommandText = $"PRAGMA table_info('{table}');";
    await using var reader = await check.ExecuteReaderAsync();

    var exists = false;
    while (await reader.ReadAsync())
    {
        var name = reader.GetString(1);
        if (string.Equals(name, column, StringComparison.OrdinalIgnoreCase))
        {
            exists = true;
            break;
        }
    }

    if (!exists)
    {
        await reader.CloseAsync();
        await using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {sqliteTypeAndConstraints};";
        await alter.ExecuteNonQueryAsync();
    }
}

static async Task EnsureAuditTableIfMissingAsync(DbContext db)
{
    var conn = db.Database.GetDbConnection();
    if (conn.State != ConnectionState.Open) await conn.OpenAsync();

    await using (var check = conn.CreateCommand())
    {
        check.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='AuditLogs';";
        var name = (string?)await check.ExecuteScalarAsync();
        if (string.IsNullOrEmpty(name))
        {
            await using var create = conn.CreateCommand();
            create.CommandText =
                @"CREATE TABLE IF NOT EXISTS ""AuditLogs"" (
                    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_AuditLogs"" PRIMARY KEY AUTOINCREMENT,
                    ""Action"" TEXT NOT NULL,
                    ""Entity"" TEXT NOT NULL,
                    ""EntityId"" INTEGER NULL,
                    ""PerformedByUserId"" INTEGER NULL,
                    ""PerformedAt"" TEXT NOT NULL DEFAULT (CURRENT_TIMESTAMP),
                    ""Details"" TEXT NULL
                  );";
            await create.ExecuteNonQueryAsync();
        }
    }

    await using (var idx1 = conn.CreateCommand())
    {
        idx1.CommandText = "CREATE INDEX IF NOT EXISTS IX_AuditLogs_PerformedAt ON AuditLogs(PerformedAt);";
        await idx1.ExecuteNonQueryAsync();
    }

    await using (var idx2 = conn.CreateCommand())
    {
        idx2.CommandText = "CREATE INDEX IF NOT EXISTS IX_AuditLogs_Entity_EntityId ON AuditLogs(Entity, EntityId);";
        await idx2.ExecuteNonQueryAsync();
    }
}
