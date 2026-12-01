using System.Text;
using DotNetEnv;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using SkillSnap.Api;
using SkillSnap.Api.Models;
using SkillSnap.Api.Services;
using Microsoft.AspNetCore.Components.WebAssembly.Server;

var builder = WebApplication.CreateBuilder(args);
var localEnvPath = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", ".env.local"));
if (File.Exists(localEnvPath))
{
    Env.NoClobber().Load(localEnvPath);
    builder.Configuration.AddEnvironmentVariables();
}

var databaseUrl = builder.Configuration["DATABASE_URL"];
var postgresConnectionString = string.IsNullOrWhiteSpace(databaseUrl)
    ? null
    : NeonPostgresConnection.ParseDatabaseUrl(databaseUrl);
if (postgresConnectionString is null && builder.Environment.IsProduction())
{
    throw new InvalidOperationException("Set DATABASE_URL to a Neon PostgreSQL connection URI in production.");
}

var webRootPath = builder.Environment.WebRootPath
    ?? Path.Combine(builder.Environment.ContentRootPath, "wwwroot");
Directory.CreateDirectory(Path.Combine(webRootPath, "uploads"));
builder.Environment.WebRootPath = webRootPath;
builder.Environment.WebRootFileProvider = new PhysicalFileProvider(webRootPath);

builder.Services.AddControllers();
builder.Services.AddSingleton<ProjectImageStorage>();
builder.Services.AddMemoryCache();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Client", policy =>
    {
        policy
            .WithOrigins("http://localhost:5039", "https://localhost:7150")
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});
builder.Services.AddDbContext<SkillSnapContext>(options =>
{
    if (postgresConnectionString is null)
    {
        options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection"));
    }
    else
    {
        options.UseNpgsql(postgresConnectionString);
    }
});
if (postgresConnectionString is not null)
{
    builder.Services.AddDbContext<PostgresSkillSnapContext>(options =>
        options.UseNpgsql(postgresConnectionString));
}
builder.Services.AddIdentity<ApplicationUser, IdentityRole>()
    .AddEntityFrameworkStores<SkillSnapContext>()
    .AddDefaultTokenProviders();
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        var signingKey = builder.Configuration["Jwt:Key"];
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = string.IsNullOrWhiteSpace(signingKey)
                ? null
                : new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

var app = builder.Build();
app.Services.GetRequiredService<ProjectImageStorage>();

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<SkillSnapContext>();
    if (postgresConnectionString is null)
    {
        await dbContext.Database.MigrateAsync();
    }
    else
    {
        var postgresContext = scope.ServiceProvider.GetRequiredService<PostgresSkillSnapContext>();
        await postgresContext.Database.MigrateAsync();
    }

    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    if (!await roleManager.RoleExistsAsync("Admin"))
    {
        var roleResult = await roleManager.CreateAsync(new IdentityRole("Admin"));
        if (!roleResult.Succeeded)
        {
            throw new InvalidOperationException(
                $"Could not create the Admin role: {string.Join("; ", roleResult.Errors.Select(error => error.Description))}");
        }
    }

    var bootstrapAdminEmail = app.Configuration["BootstrapAdmin:Email"];
    if (!string.IsNullOrWhiteSpace(bootstrapAdminEmail))
    {
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var bootstrapAdmin = await userManager.FindByEmailAsync(bootstrapAdminEmail);

        if (bootstrapAdmin is null)
        {
            app.Logger.LogWarning(
                "Bootstrap Admin account {Email} was not found. Register that account, then restart the API.",
                bootstrapAdminEmail);
        }
        else if (!await userManager.IsInRoleAsync(bootstrapAdmin, "Admin"))
        {
            var assignmentResult = await userManager.AddToRoleAsync(bootstrapAdmin, "Admin");
            if (!assignmentResult.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Could not assign the Admin role: {string.Join("; ", assignmentResult.Errors.Select(error => error.Description))}");
            }
        }
    }
}

app.UseCors("Client");
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseDefaultFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapFallbackToFile("index.html");

app.Run();
