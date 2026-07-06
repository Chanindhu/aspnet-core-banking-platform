using BankWebApi.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// --- EF Core + SQLite (NET 6, EF Core 6) ---
builder.Services.AddDbContext<AppDbContext>(opt =>
    opt.UseSqlite(builder.Configuration.GetConnectionString("Default")));

// Controllers + Swagger
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// Ensure ./Data exists so SQLite can create the file
Directory.CreateDirectory(Path.Combine(app.Environment.ContentRootPath, "Data"));

// Minimal global error handler → ProblemDetails 500
app.UseExceptionHandler(a => a.Run(async context =>
{
    var result = Results.Problem(
        title: "Unexpected error",
        statusCode: StatusCodes.Status500InternalServerError);
    await result.ExecuteAsync(context);
}));

// Create DB (if missing) and seed once at startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.EnsureCreatedAsync();     // (or MigrateAsync() if you add migrations)
    await Seeder.SeedAsync(db);
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// app.UseHttpsRedirection(); // enable if you’ve set up dev certs
app.MapControllers();
app.Run();
