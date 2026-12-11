using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Api.Endpoints;

public static class ProfileEndpoints
{
    public static IEndpointRouteBuilder MapProfileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/me/private-details", GetMineAsync).RequireAuthorization();
        endpoints.MapPut("/api/v1/me/private-details", UpdateMineAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/admin/users/{userId:guid}", GetAdminDetailsAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> GetMineAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        return user is null ? Results.Unauthorized() : Results.Ok(ToResponse(user));
    }

    private static async Task<IResult> UpdateMineAsync(
        PrivateAccountDetailsRequest request, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();

        static bool IsValid(string? value, int maxLength) =>
            !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maxLength;

        switch (user.AccountType)
        {
            case AccountType.Student:
                if (!IsValid(request.IdNumber, 255) || !IsValid(request.Affiliation, 255))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["studentDetails"] = ["Enter your Student ID and college or program."] });
                user.IdNumber = request.IdNumber!.Trim();
                user.Affiliation = request.Affiliation!.Trim();
                user.VerificationStatus = user.InstitutionalEmailVerifiedAt is not null
                    && settings.Value.StudentVerification.AutoVerifyInstitutionalEmail
                        ? VerificationStatus.Verified
                        : VerificationStatus.Pending;
                break;
            case AccountType.FacultyStaff:
                if (!IsValid(request.IdNumber, 255) || !IsValid(request.Affiliation, 255))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["facultyDetails"] = ["Enter your employee ID and department or unit."] });
                user.EmployeeId = request.IdNumber!.Trim();
                user.DepartmentUnit = request.Affiliation!.Trim();
                user.VerificationStatus = VerificationStatus.Pending;
                break;
            case AccountType.Organization:
                if (!IsValid(request.OrganizationName, 255) || !IsValid(request.Position, 255)
                    || !IsValid(request.SupportingInfo, 1000))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["organizationDetails"] = ["Enter the organization, representative position, and supporting description."] });
                user.OrganizationName = request.OrganizationName!.Trim();
                user.Position = request.Position!.Trim();
                user.SupportingInfo = request.SupportingInfo!.Trim();
                user.VerificationStatus = VerificationStatus.Pending;
                break;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(ToResponse(user));
    }

    private static async Task<IResult> GetAdminDetailsAsync(
        Guid userId, ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var admin = await AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var user = await db.Users.SingleOrDefaultAsync(item => item.Id == userId, cancellationToken);
        return user is null ? Results.NotFound() : Results.Ok(ToResponse(user));
    }

    private static PrivateAccountDetailsResponse ToResponse(TaskMateUser user) => new(
        user.Id,
        user.Name,
        user.Email ?? string.Empty,
        user.AccountType.ToString(),
        user.VerificationStatus.ToString(),
        user.IdNumber,
        user.InstitutionalEmail,
        user.InstitutionalEmailVerifiedAt,
        user.Affiliation,
        user.EmployeeId,
        user.DepartmentUnit,
        user.OrganizationName,
        user.Position,
        user.SupportingInfo);
}
