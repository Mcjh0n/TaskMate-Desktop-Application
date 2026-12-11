using TaskMate.Domain.Access;

namespace TaskMate.Contracts;

public sealed record RegisterRequest(
    string Name,
    string Email,
    string Password,
    string PasswordConfirmation,
    AccountType AccountType,
    string? IdNumber = null,
    string? Affiliation = null,
    string? OrganizationName = null,
    string? Position = null,
    string? SupportingInfo = null);

public sealed record LoginRequest(string Email, string Password);
public sealed record AuthTokenResponse(string AccessToken, DateTimeOffset ExpiresAt, CurrentUserResponse User);
public sealed record CurrentUserResponse(Guid Id, string Name, string Email, string AccountType, string VerificationStatus, bool CanBrowse, bool CanApply, bool CanPost, bool IsAdministrator);
public sealed record VerifyEmailRequest(string Email, string Code);
public sealed record SendCodeResponse(string Message);
public sealed record InstitutionalEmailRequest(string InstitutionalEmail);
public sealed record VerificationDecisionRequest(string Decision, string? Note = null);
public sealed record PrivateAccountDetailsRequest(
    string? IdNumber,
    string? Affiliation,
    string? OrganizationName,
    string? Position,
    string? SupportingInfo);
public sealed record PrivateAccountDetailsResponse(
    Guid Id,
    string Name,
    string Email,
    string AccountType,
    string VerificationStatus,
    string? IdNumber,
    string? InstitutionalEmail,
    DateTimeOffset? InstitutionalEmailVerifiedAt,
    string? Affiliation,
    string? EmployeeId,
    string? DepartmentUnit,
    string? OrganizationName,
    string? Position,
    string? SupportingInfo);
