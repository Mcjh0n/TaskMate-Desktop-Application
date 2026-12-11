using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using TaskMate.Api.Authentication;
using TaskMate.Api.Endpoints;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Email;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.Configure<TaskMateOptions>(
    builder.Configuration.GetSection(TaskMateOptions.SectionName));
builder.Services.Configure<EmailDeliveryOptions>(
    builder.Configuration.GetSection(EmailDeliveryOptions.SectionName));

var connectionString = builder.Configuration.GetConnectionString("TaskMate");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "Configure ConnectionStrings:TaskMate for the API server.");
}

builder.Services.AddDbContext<TaskMateDbContext>(options =>
    options.UseNpgsql(
        connectionString,
        postgres => postgres.MigrationsAssembly("TaskMate.Infrastructure")));

builder.Services
    .AddIdentityCore<TaskMateUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<TaskMateDbContext>();

builder.Services.AddScoped<IEmailDelivery, SmtpEmailDelivery>();
builder.Services.AddScoped<EmailVerificationService>();
builder.Services.AddScoped<TaskMateNotifications>();
builder.Services.AddScoped<ReportEvidenceStorage>();
builder.Services
    .AddAuthentication(ApiTokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, ApiTokenAuthenticationHandler>(
        ApiTokenAuthenticationHandler.SchemeName,
        _ => { });
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("register", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromHours(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
    options.AddPolicy("verification", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 6,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
    options.AddPolicy("messages", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? context.Connection.RemoteIpAddress?.ToString()
            ?? "local",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Clamp(builder.Configuration.GetValue("TaskMate:Messages:RateLimitPerMinute", 10), 1, 120),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/api/v1/health", async (
    TaskMateDbContext db,
    CancellationToken cancellationToken) =>
{
    try
    {
        var databaseAvailable = await db.Database.CanConnectAsync(cancellationToken);
        var response = databaseAvailable
            ? new ApiHealthResponse("ok", "connected")
            : new ApiHealthResponse("degraded", "unavailable");

        return databaseAvailable
            ? Results.Ok(response)
            : Results.Json(response, statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch
    {
        return Results.Json(
            new ApiHealthResponse("degraded", "unavailable"),
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}).WithName("GetTaskMateHealth");

app.MapAuthEndpoints();
app.MapProfileEndpoints();
app.MapConfigurationEndpoints();
app.MapTaskEndpoints();
app.MapApplicationEndpoints();
app.MapClassScheduleEndpoints();
app.MapAgreementEndpoints();
app.MapPaymentEndpoints();
app.MapMessageEndpoints();
app.MapNotificationEndpoints();
app.MapRatingEndpoints();
app.MapReportEndpoints();

app.Run();

public partial class Program;





