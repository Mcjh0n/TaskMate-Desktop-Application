using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;

var command = args.FirstOrDefault();
if (command is null || string.Equals(command, "help", StringComparison.OrdinalIgnoreCase))
{
    PrintUsage();
    return 0;
}

var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__TaskMate");
if (string.IsNullOrWhiteSpace(connectionString))
{
    Console.Error.WriteLine("Set ConnectionStrings__TaskMate for the API database before running this command.");
    return 2;
}

var options = new DbContextOptionsBuilder<TaskMateDbContext>()
    .UseNpgsql(connectionString)
    .Options;

await using var db = new TaskMateDbContext(options);
try
{
    if (string.Equals(command, "grant-admin", StringComparison.OrdinalIgnoreCase) && args.Length == 2)
    {
        var provisioner = new TaskMateAdministratorProvisioner(db);
        var changed = await provisioner.GrantByEmailAsync(args[1]);
        Console.WriteLine(changed ? "Administrator access granted." : "The account is already an administrator.");
        return 0;
    }

    var pendingFaculty = args.Length == 2 && string.Equals(args[1], "--pending-faculty", StringComparison.OrdinalIgnoreCase);
    if (string.Equals(command, "seed-demo-accounts", StringComparison.OrdinalIgnoreCase)
        && (args.Length == 1 || pendingFaculty))
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("Demo accounts may only be created when ASPNETCORE_ENVIRONMENT is Development.");
            return 2;
        }

        var demoPassword = Environment.GetEnvironmentVariable("TASKMATE_DEMO_PASSWORD");
        if (string.IsNullOrWhiteSpace(demoPassword) || demoPassword.Length < 12
            || !demoPassword.Any(char.IsUpper) || !demoPassword.Any(char.IsLower)
            || !demoPassword.Any(char.IsDigit) || !demoPassword.Any(character => !char.IsLetterOrDigit(character)))
        {
            Console.Error.WriteLine("Set TASKMATE_DEMO_PASSWORD to a 12-character password with upper and lower case letters, a number, and a symbol.");
            return 2;
        }

        var now = DateTimeOffset.UtcNow;
        var demoUsers = new[]
        {
            new TaskMateUser
            {
                Id = Guid.NewGuid(), Name = "Demo Student", UserName = "student.demo@example.test",
                Email = "student.demo@example.test", NormalizedUserName = "STUDENT.DEMO@EXAMPLE.TEST",
                NormalizedEmail = "STUDENT.DEMO@EXAMPLE.TEST", EmailConfirmed = true,
                AccountType = AccountType.Student, VerificationStatus = VerificationStatus.Verified,
                IdNumber = "DEMO-STUDENT-001", Affiliation = "Demo College",
                InstitutionalEmail = "student.demo@cmu.edu.ph", InstitutionalEmailVerifiedAt = now,
                CreatedAt = now, SecurityStamp = Guid.NewGuid().ToString(), ConcurrencyStamp = Guid.NewGuid().ToString(),
            },
            new TaskMateUser
            {
                Id = Guid.NewGuid(), Name = "Demo Organization Representative", UserName = "poster.demo@example.test",
                Email = "poster.demo@example.test", NormalizedUserName = "POSTER.DEMO@EXAMPLE.TEST",
                NormalizedEmail = "POSTER.DEMO@EXAMPLE.TEST", EmailConfirmed = true,
                AccountType = AccountType.Organization, VerificationStatus = VerificationStatus.Verified,
                OrganizationName = "TaskMate Demo Office", Position = "Demo Representative",
                SupportingInfo = "Synthetic local account for testing TaskMate workflows.",
                CreatedAt = now, SecurityStamp = Guid.NewGuid().ToString(), ConcurrencyStamp = Guid.NewGuid().ToString(),
            },
            new TaskMateUser
            {
                Id = Guid.NewGuid(), Name = "Demo Faculty Member", UserName = "faculty.demo@example.test",
                Email = "faculty.demo@example.test", NormalizedUserName = "FACULTY.DEMO@EXAMPLE.TEST",
                NormalizedEmail = "FACULTY.DEMO@EXAMPLE.TEST", EmailConfirmed = true,
                AccountType = AccountType.FacultyStaff,
                VerificationStatus = pendingFaculty ? VerificationStatus.Pending : VerificationStatus.Verified,
                EmployeeId = "DEMO-EMPLOYEE-001", DepartmentUnit = "TaskMate Demo Unit",
                CreatedAt = now, SecurityStamp = Guid.NewGuid().ToString(), ConcurrencyStamp = Guid.NewGuid().ToString(),
            },
        };
        var demoEmails = demoUsers.Select(user => user.NormalizedEmail!).ToArray();
        if (await db.Users.AnyAsync(user => user.NormalizedEmail != null && demoEmails.Contains(user.NormalizedEmail)))
        {
            Console.Error.WriteLine("A demo account address already exists. No demo accounts were changed.");
            return 2;
        }

        var hasher = new PasswordHasher<TaskMateUser>();
        foreach (var user in demoUsers)
        {
            user.PasswordHash = hasher.HashPassword(user, demoPassword);
            db.Users.Add(user);
        }
        await db.SaveChangesAsync();
        Console.WriteLine("Created synthetic Student, Faculty/Staff, and Organization test accounts. Use TASKMATE_DEMO_PASSWORD to sign in.");
        if (pendingFaculty) Console.WriteLine("The synthetic faculty account is awaiting administrator verification.");
        return 0;
    }

    if (string.Equals(command, "seed-demo-admin", StringComparison.OrdinalIgnoreCase) && args.Length == 1)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("The demo administrator may only be created when ASPNETCORE_ENVIRONMENT is Development.");
            return 2;
        }

        var demoPassword = Environment.GetEnvironmentVariable("TASKMATE_DEMO_PASSWORD");
        if (string.IsNullOrWhiteSpace(demoPassword) || demoPassword.Length < 12
            || !demoPassword.Any(char.IsUpper) || !demoPassword.Any(char.IsLower)
            || !demoPassword.Any(char.IsDigit) || !demoPassword.Any(character => !char.IsLetterOrDigit(character)))
        {
            Console.Error.WriteLine("Set TASKMATE_DEMO_PASSWORD to a 12-character password with upper and lower case letters, a number, and a symbol.");
            return 2;
        }

        const string demoAdminEmail = "admin.demo@example.test";
        const string normalizedDemoAdminEmail = "ADMIN.DEMO@EXAMPLE.TEST";
        if (await db.Users.AnyAsync(user => user.NormalizedEmail == normalizedDemoAdminEmail))
        {
            Console.Error.WriteLine("The demo administrator address already exists. No account was changed.");
            return 2;
        }

        var now = DateTimeOffset.UtcNow;
        var demoAdmin = new TaskMateUser
        {
            Id = Guid.NewGuid(), Name = "Demo Administrator", UserName = demoAdminEmail,
            Email = demoAdminEmail, NormalizedUserName = normalizedDemoAdminEmail,
            NormalizedEmail = normalizedDemoAdminEmail, EmailConfirmed = true,
            AccountType = AccountType.FacultyStaff, VerificationStatus = VerificationStatus.Verified,
            EmployeeId = "DEMO-ADMIN-001", DepartmentUnit = "TaskMate Demo Team",
            CreatedAt = now, SecurityStamp = Guid.NewGuid().ToString(), ConcurrencyStamp = Guid.NewGuid().ToString(),
        };
        demoAdmin.PasswordHash = new PasswordHasher<TaskMateUser>().HashPassword(demoAdmin, demoPassword);

        await using var transaction = await db.Database.BeginTransactionAsync();
        db.Users.Add(demoAdmin);
        await db.SaveChangesAsync();
        await new TaskMateAdministratorProvisioner(db).GrantByEmailAsync(demoAdminEmail);
        await transaction.CommitAsync();

        Console.WriteLine("Created one verified synthetic admin test account through the trusted administrator provisioner.");
        return 0;
    }

    if (string.Equals(command, "prune-notifications", StringComparison.OrdinalIgnoreCase) && args.Length <= 2)
    {
        var configuredDays = args.Length == 2
            ? args[1]
            : Environment.GetEnvironmentVariable("TaskMate__Notifications__RetentionDays");
        if (string.IsNullOrWhiteSpace(configuredDays))
        {
            Console.WriteLine("Notification retention is unset; no notifications were removed.");
            return 0;
        }
        if (!int.TryParse(configuredDays, out var days) || days < 1)
        {
            Console.Error.WriteLine("Retention days must be a positive whole number.");
            return 2;
        }
        var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
        var removed = await db.Notifications.Where(item => item.CreatedAt < cutoff).ExecuteDeleteAsync();
        Console.WriteLine($"Removed {removed} notification(s) older than {days} day(s).");
        return 0;
    }

    PrintUsage();
    return 2;
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

static void PrintUsage()
{
    Console.WriteLine("TaskMate maintenance commands");
    Console.WriteLine("  grant-admin <verified-account-email>");
    Console.WriteLine("  seed-demo-accounts [--pending-faculty] (Development only; requires TASKMATE_DEMO_PASSWORD)");
    Console.WriteLine("  seed-demo-admin (Development only; requires TASKMATE_DEMO_PASSWORD)");
    Console.WriteLine("  prune-notifications [retention-days]");
    Console.WriteLine("Notification pruning is manual. Retention days can be set with TaskMate__Notifications__RetentionDays.");
}
