using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using TaskMate.Domain.Access;
using TaskMate.Domain.Scheduling;

namespace TaskMate.Infrastructure.Identity;

/// <summary>
/// Server-side identity. API responses must be explicitly mapped and authorized.
/// Never serialize this entity directly.
/// </summary>
public sealed class TaskMateUser : IdentityUser<Guid>
{
    private string _classScheduleJson = "[]";

    public string Name { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? FirstName { get; set; }
    public string? MiddleInitial { get; set; }
    public string? LastName { get; set; }
    public AccountType AccountType { get; set; } = AccountType.Student;
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Unverified;
    public string? IdNumber { get; set; }
    public string? InstitutionalEmail { get; set; }
    public DateTimeOffset? InstitutionalEmailVerifiedAt { get; set; }
    public string? Affiliation { get; set; }
    public string? EmployeeId { get; set; }
    public string? DepartmentUnit { get; set; }
    public string? OrganizationName { get; set; }
    public string? Position { get; set; }
    public string? SupportingInfo { get; set; }

    // This is deliberately not part of any request contract or shared API response.
    public bool IsAdministrator { get; private set; }

    public IReadOnlyList<ClassScheduleBlock> GetClassSchedule()
    {
        return JsonSerializer.Deserialize<List<ClassScheduleBlock>>(_classScheduleJson) ?? [];
    }

    public void ReplaceClassSchedule(IEnumerable<ClassScheduleBlock> blocks)
    {
        _classScheduleJson = JsonSerializer.Serialize(blocks);
    }

    internal void GrantAdministrator() => IsAdministrator = true;
}

