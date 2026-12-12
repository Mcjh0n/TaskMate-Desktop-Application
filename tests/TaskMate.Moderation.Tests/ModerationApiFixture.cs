using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Moderation.Tests;

public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ModerationApiFixture.ConnectionVariable)))
            Skip = $"Set {ModerationApiFixture.ConnectionVariable} to an isolated local PostgreSQL test server.";
    }
}

public sealed record TestSession(Guid UserId, HttpClient Api) : IDisposable
{
    public void Dispose() => Api.Dispose();
}

public sealed class ModerationApiFixture : IAsyncLifetime
{
    internal const string ConnectionVariable = "TASKMATE_TEST_POSTGRES";
    private readonly string databaseName = $"taskmate_moderation_{Guid.NewGuid():N}";
    private string? adminConnection;
    private string testConnection = string.Empty;
    private bool databaseCreated;
    private Process? api;
    private Uri? address;

    public async Task InitializeAsync()
    {
        var raw = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(raw)) return;

        var connection = new NpgsqlConnectionStringBuilder(raw);
        if (connection.Host is not ("127.0.0.1" or "::1" or "localhost"))
            throw new InvalidOperationException($"{ConnectionVariable} must use local PostgreSQL.");
        connection.Database = "postgres";
        adminConnection = connection.ConnectionString;

        try
        {
            await ExecuteAdminAsync($"CREATE DATABASE \"{databaseName}\"");
            databaseCreated = true;
            connection.Database = databaseName;
            testConnection = connection.ConnectionString;
            await using var db = OpenDatabase();
            await db.Database.MigrateAsync();
            address = await StartApiAsync();
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    public TaskMateDbContext OpenDatabase() => new(
        new DbContextOptionsBuilder<TaskMateDbContext>().UseNpgsql(testConnection).Options);

    public async Task<TestSession> CreateSessionAsync(
        AccountType accountType, VerificationStatus verification = VerificationStatus.Verified, bool isAdmin = false)
    {
        var userId = Guid.NewGuid();
        var email = $"fixture-{userId:N}@example.test";
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var now = DateTimeOffset.UtcNow;
        await using var db = OpenDatabase();
        db.Users.Add(new TaskMateUser
        {
            Id = userId,
            Name = isAdmin ? "Demo Administrator" : $"Demo {accountType}",
            Email = email,
            UserName = email,
            NormalizedEmail = email.ToUpperInvariant(),
            NormalizedUserName = email.ToUpperInvariant(),
            EmailConfirmed = true,
            AccountType = accountType,
            VerificationStatus = verification,
            EmployeeId = accountType == AccountType.FacultyStaff ? $"TEST-{userId:N}" : null,
            DepartmentUnit = accountType == AccountType.FacultyStaff ? "Synthetic Campus Office" : null,
        });
        db.ApiSessions.Add(new ApiSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(15),
        });
        await db.SaveChangesAsync();
        if (isAdmin)
            await new TaskMateAdministratorProvisioner(db).GrantByEmailAsync(email);

        var client = new HttpClient { BaseAddress = address, Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new TestSession(userId, client);
    }

    private async Task<Uri> StartApiAsync()
    {
        var path = typeof(global::Program).Assembly.Location;
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(path)!,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.ArgumentList.Add(path);
        start.Environment["DOTNET_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["ConnectionStrings__TaskMate"] = testConnection;
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        start.Environment["Logging__LogLevel__Microsoft.Hosting.Lifetime"] = "Information";
        start.Environment["TaskMate__RequireInstitutionalEmail"] = "false";

        var ready = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) =>
        {
            const string label = "Now listening on:";
            if (e.Data is not { } line) return;
            var index = line.IndexOf(label, StringComparison.Ordinal);
            if (index >= 0 && Uri.TryCreate(line[(index + label.Length)..].Trim(), UriKind.Absolute, out var uri))
                ready.TrySetResult(uri);
        };
        process.ErrorDataReceived += (_, _) => { };
        process.Exited += (_, _) => ready.TrySetException(new InvalidOperationException(
            $"The isolated TaskMate API exited with code {process.ExitCode} before opening its loopback port."));
        if (!process.Start()) throw new InvalidOperationException("Could not start the isolated TaskMate API.");
        api = process;
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return await ready.Task.WaitAsync(TimeSpan.FromSeconds(25));
    }

    private async Task ExecuteAdminAsync(string commandText)
    {
        await using var connection = new NpgsqlConnection(adminConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(commandText, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task DisposeAsync()
    {
        if (api is not null)
        {
            if (!api.HasExited)
            {
                api.Kill(entireProcessTree: true);
                await api.WaitForExitAsync();
            }
            api.Dispose();
            api = null;
        }
        if (databaseCreated)
        {
            await ExecuteAdminAsync($"DROP DATABASE \"{databaseName}\" WITH (FORCE)");
            databaseCreated = false;
        }
    }
}
