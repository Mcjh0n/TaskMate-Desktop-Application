using System.Security.Claims;
using TaskMate.Api.Authentication;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Email;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Api.Services;

namespace TaskMate.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var auth = endpoints.MapGroup("/api/v1/auth");

        auth.MapPost("/register", RegisterAsync)
            .AllowAnonymous()
            .RequireRateLimiting("register");
        auth.MapPost("/verify-email", VerifyEmailAsync)
            .AllowAnonymous()
            .RequireRateLimiting("verification");
        auth.MapPost("/login", LoginAsync)
            .AllowAnonymous()
            .RequireRateLimiting("login");

        auth.MapPost("/logout", LogoutAsync).RequireAuthorization();
        auth.MapPost("/student/institutional-code", SendInstitutionalCodeAsync)
            .RequireAuthorization()
            .RequireRateLimiting("verification");
        auth.MapPost("/student/institutional-verify", VerifyInstitutionalCodeAsync)
            .RequireAuthorization()
            .RequireRateLimiting("verification");

        endpoints.MapGet("/api/v1/me", GetMeAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/admin/users", GetPendingUsersAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/admin/users/{userId:guid}/verification", DecideVerificationAsync)
            .RequireAuthorization();

        return endpoints;
    }

    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        UserManager<TaskMateUser> users,
        TaskMateDbContext db,
        EmailVerificationService verification,
        IOptions<TaskMateOptions> options,
        CancellationToken cancellationToken)
    {
        var validation = ValidateRegistration(request, options.Value);
        if (validation is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["registration"] = [validation] });
        }

        var email = request.Email.Trim();
        if (await users.FindByEmailAsync(email) is not null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["An account with this email already exists."] });
        }

        var isInstitutional = HasInstitutionalDomain(email, options.Value);
        var hasStudentDetails = !string.IsNullOrWhiteSpace(request.IdNumber)
            && !string.IsNullOrWhiteSpace(request.Affiliation);
        var initialVerification = request.AccountType == AccountType.Student
            && !isInstitutional
            && !hasStudentDetails
                ? VerificationStatus.Unverified
                : VerificationStatus.Pending;

        var user = new TaskMateUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
            Name = Clean(request.Name, 160),
            AccountType = request.AccountType,
            VerificationStatus = initialVerification,
            IdNumber = request.AccountType == AccountType.Student ? CleanNullable(request.IdNumber, 255) : null,
            Affiliation = request.AccountType != AccountType.Organization ? CleanNullable(request.Affiliation, 255) : null,
            InstitutionalEmail = isInstitutional ? email : null,
            OrganizationName = request.AccountType == AccountType.Organization ? CleanNullable(request.OrganizationName, 255) : null,
            Position = request.AccountType == AccountType.Organization ? CleanNullable(request.Position, 255) : null,
            SupportingInfo = request.AccountType == AccountType.Organization ? CleanNullable(request.SupportingInfo, 1000) : null,
            EmployeeId = request.AccountType == AccountType.FacultyStaff ? CleanNullable(request.IdNumber, 255) : null,
            DepartmentUnit = request.AccountType == AccountType.FacultyStaff ? CleanNullable(request.Affiliation, 255) : null,

            EmailConfirmed = false,
        };

        var createResult = await users.CreateAsync(user, request.Password);
        if (!createResult.Succeeded)
        {
            return Results.ValidationProblem(
                createResult.Errors.ToDictionary(
                    error => error.Code,
                    error => new[] { error.Description }));
        }

        try
        {
            await verification.SendAsync(
                user,
                email,
                EmailVerificationService.AccountEmailPurpose,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Results.Problem(
                "Email delivery is not configured. Ask the administrator to configure the API email service before registering.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (System.Net.Mail.SmtpException)
        {
            return Results.Problem(
                "The verification email could not be sent. Try again later.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Accepted(
            "/api/v1/auth/verify-email",
            new SendCodeResponse("Check your email for a 6-digit verification code."));
    }

    private static async Task<IResult> VerifyEmailAsync(
        VerifyEmailRequest request,
        UserManager<TaskMateUser> users,
        EmailVerificationService verification,
        IOptions<TaskMateOptions> options,
        CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return Results.BadRequest(new { message = "The code is invalid or expired." });
        }

        var valid = await verification.VerifyAsync(
            user,
            user.Email!,
            EmailVerificationService.AccountEmailPurpose,
            request.Code.Trim(),
            cancellationToken);
        if (!valid)
        {
            return Results.BadRequest(new { message = "The code is invalid or expired." });
        }

        user.EmailConfirmed = true;
        var campusStudent = user.AccountType == AccountType.Student && HasInstitutionalDomain(user.Email!, options.Value);
        if (campusStudent)
        {
            user.InstitutionalEmail = user.Email;
            user.InstitutionalEmailVerifiedAt ??= DateTimeOffset.UtcNow;
            if (CanAutoVerifyStudent(user, options.Value))
                user.VerificationStatus = VerificationStatus.Verified;
        }
        await users.UpdateAsync(user);
        var message = campusStudent && user.VerificationStatus == VerificationStatus.Verified
            ? "Email confirmed. Your CMU student account is verified. You can now sign in."
            : "Email verified. You can now sign in.";
        return Results.Ok(new SendCodeResponse(message));
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        UserManager<TaskMateUser> users,
        TaskMateDbContext db,
        IOptions<TaskMateOptions> options)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !await users.CheckPasswordAsync(user, request.Password))
        {
            return Results.Unauthorized();
        }

        if (!user.EmailConfirmed)
        {
            return Results.Problem(
                "Verify your email before signing in.",
                statusCode: StatusCodes.Status403Forbidden);
        }

        var rawToken = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(
            System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var tokenHash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(rawToken)));
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddHours(Math.Clamp(options.Value.SessionHours, 1, 24 * 30));
        var session = new ApiSession
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = tokenHash,
            CreatedAt = now,
            ExpiresAt = expiresAt,
        };

        db.ApiSessions.Add(session);
        await db.SaveChangesAsync();

        return Results.Ok(new AuthTokenResponse(rawToken, expiresAt, ToResponse(user, options.Value)));
    }

    private static async Task<IResult> LogoutAsync(
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var rawId = principal.FindFirstValue(ApiTokenAuthenticationHandler.SessionClaim);
        if (!Guid.TryParse(rawId, out var sessionId))
        {
            return Results.NoContent();
        }

        var session = await db.ApiSessions.SingleOrDefaultAsync(item => item.Id == sessionId, cancellationToken);
        if (session is not null && session.RevokedAt is null)
        {
            session.RevokedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> SendInstitutionalCodeAsync(
        InstitutionalEmailRequest request,
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        EmailVerificationService verification,
        IOptions<TaskMateOptions> options,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || user.AccountType != AccountType.Student || user.IsAdministrator)
        {
            return Results.Forbid();
        }

        var institutionalEmail = request.InstitutionalEmail.Trim();
        if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(institutionalEmail)
            || !HasInstitutionalDomain(institutionalEmail, options.Value))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["institutionalEmail"] = ["Use an approved CMU institutional email address."] });
        }

        user.InstitutionalEmail = institutionalEmail;
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            await verification.SendAsync(
                user,
                institutionalEmail,
                EmailVerificationService.StudentInstitutionalEmailPurpose,
                cancellationToken);
        }
        catch (InvalidOperationException)
        {
            return Results.Problem("Email delivery is not configured on the API server.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (System.Net.Mail.SmtpException)
        {
            return Results.Problem("The verification email could not be sent. Try again later.", statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        return Results.Accepted(
            "/api/v1/auth/student/institutional-verify",
            new SendCodeResponse("Check your institutional email for a 6-digit verification code."));
    }

    private static async Task<IResult> VerifyInstitutionalCodeAsync(
        VerifyEmailRequest request,
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        EmailVerificationService verification,
        IOptions<TaskMateOptions> options,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || user.AccountType != AccountType.Student || user.IsAdministrator)
        {
            return Results.Forbid();
        }

        var email = user.InstitutionalEmail;
        if (string.IsNullOrWhiteSpace(email)
            || !string.Equals(email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Results.BadRequest(new { message = "The code is invalid or expired." });
        }

        var valid = await verification.VerifyAsync(
            user,
            email,
            EmailVerificationService.StudentInstitutionalEmailPurpose,
            request.Code.Trim(),
            cancellationToken);
        if (!valid)
        {
            return Results.BadRequest(new { message = "The code is invalid or expired." });
        }

        user.InstitutionalEmailVerifiedAt = DateTimeOffset.UtcNow;
        if (CanAutoVerifyStudent(user, options.Value))
        {
            user.VerificationStatus = VerificationStatus.Verified;
        }
        else
        {
            user.VerificationStatus = VerificationStatus.Pending;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToResponse(user, options.Value));
    }

    private static async Task<IResult> GetMeAsync(
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        IOptions<TaskMateOptions> options,
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(principal, db, cancellationToken);
        return user is null ? Results.Unauthorized() : Results.Ok(ToResponse(user, options.Value));
    }

    private static async Task<IResult> GetPendingUsersAsync(
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var admin = await CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator)
        {
            return Results.Forbid();
        }

        var users = await db.Users
            .Where(user => user.VerificationStatus == VerificationStatus.Pending
                || user.VerificationStatus == VerificationStatus.MoreInfoRequested)
            .OrderBy(user => user.CreatedAt)
            .Select(user => new
            {
                user.Id,
                user.Name,
                AccountType = user.AccountType.ToString(),
                VerificationStatus = user.VerificationStatus.ToString(),
                SubmittedAt = user.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        return Results.Ok(users);
    }

    private static async Task<IResult> DecideVerificationAsync(
        Guid userId,
        VerificationDecisionRequest request,
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var admin = await CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator)
        {
            return Results.Forbid();
        }

        var target = await db.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
        if (target is null)
        {
            return Results.NotFound();
        }

        target.VerificationStatus = request.Decision.Trim().ToLowerInvariant() switch
        {
            "approve" => VerificationStatus.Verified,
            "reject" => VerificationStatus.Rejected,
            "request_changes" => VerificationStatus.MoreInfoRequested,
            _ => target.VerificationStatus,
        };
        if (request.Decision.Trim().ToLowerInvariant() is not ("approve" or "reject" or "request_changes"))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["decision"] = ["Choose approve, reject, or request_changes."] });
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { target.Id, Status = target.VerificationStatus.ToString() });
    }

    internal static async Task<TaskMateUser?> CurrentUserAsync(
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var value = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id)
            ? await db.Users.SingleOrDefaultAsync(user => user.Id == id, cancellationToken)
            : null;
    }

    internal static CurrentUserResponse ToResponse(TaskMateUser user, TaskMateOptions options)
    {
        var context = new AccountAccessContext(user.AccountType, user.VerificationStatus, user.IsAdministrator);
        var rules = options.ToAccessRules();
        return new CurrentUserResponse(
            user.Id,
            user.Name,
            user.Email ?? string.Empty,
            user.AccountType.ToString(),
            user.VerificationStatus.ToString(),
            TaskMateAccessPolicy.CanBrowse(context, rules),
            TaskMateAccessPolicy.CanApply(context),
            TaskMateAccessPolicy.CanPost(context, rules),
            user.IsAdministrator);
    }

    private static string? ValidateRegistration(RegisterRequest request, TaskMateOptions options)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 160)
        {
            return "Enter a name with no more than 160 characters.";
        }

        if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(request.Email))
        {
            return "Enter a valid email address.";
        }

        if (!string.Equals(request.Password, request.PasswordConfirmation, StringComparison.Ordinal))
        {
            return "Password confirmation does not match.";
        }

        var isInstitutional = HasInstitutionalDomain(request.Email, options);
        if (options.RequireInstitutionalEmail
            && request.AccountType is AccountType.Student or AccountType.FacultyStaff
            && !isInstitutional)
        {
            return "Use your CMU institutional email address.";
        }

        if (request.AccountType is AccountType.Student or AccountType.FacultyStaff)
        {
            var hasId = !string.IsNullOrWhiteSpace(request.IdNumber);
            var hasAffiliation = !string.IsNullOrWhiteSpace(request.Affiliation);
            var mayDeferStudentDetails = request.AccountType == AccountType.Student
                && !options.RequireInstitutionalEmail
                && !isInstitutional;

            if (hasId != hasAffiliation)
            {
                return "Student ID or employee ID and college/program or department/unit must be provided together.";
            }

            if (!mayDeferStudentDetails && (!hasId || !hasAffiliation))
            {
                return request.AccountType == AccountType.Student
                    ? "Enter your Student ID and college/program."
                    : "Enter your employee ID and department/unit.";
            }
        }

        if (request.AccountType == AccountType.Organization
            && (string.IsNullOrWhiteSpace(request.OrganizationName)
                || string.IsNullOrWhiteSpace(request.Position)
                || string.IsNullOrWhiteSpace(request.SupportingInfo)))
        {
            return "Enter the organization name, representative position, and supporting description.";
        }

        return null;
    }

    private static bool HasInstitutionalDomain(string email, TaskMateOptions options)
    {
        var domain = email.Trim().Split('@').LastOrDefault();
        return domain is not null && options.InstitutionalEmailDomains
            .Any(allowed => string.Equals(domain, allowed.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static bool CanAutoVerifyStudent(TaskMateUser user, TaskMateOptions options) =>
        options.StudentVerification.AutoVerifyInstitutionalEmail
        && !string.IsNullOrWhiteSpace(user.IdNumber)
        && !string.IsNullOrWhiteSpace(user.Affiliation);

    private static string Clean(string value, int maxLength)
    {
        var cleaned = Regex.Replace(value.Trim(), @"\s+", " ");
        return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength];
    }

    private static string? CleanNullable(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : Clean(value, maxLength);
}



