using TaskMate.Domain.Access;
using Xunit;

namespace TaskMate.Domain.Tests;

public sealed class TaskMateAccessPolicyTests
{
    private static readonly TaskMateAccessRules DefaultRules = new(
        StudentsCanPost: true,
        UnverifiedStudentsCanBrowse: true);

    [Fact]
    public void Unverified_students_can_preview_browse_but_cannot_apply_or_post()
    {
        var student = new AccountAccessContext(
            AccountType.Student,
            VerificationStatus.Pending,
            IsAdministrator: false);

        Assert.True(TaskMateAccessPolicy.CanBrowse(student, DefaultRules));
        Assert.False(TaskMateAccessPolicy.CanApply(student));
        Assert.False(TaskMateAccessPolicy.CanPost(student, DefaultRules));
    }

    [Fact]
    public void Browse_preview_can_be_disabled_by_configuration()
    {
        var student = new AccountAccessContext(
            AccountType.Student,
            VerificationStatus.Unverified,
            IsAdministrator: false);

        Assert.False(TaskMateAccessPolicy.CanBrowse(
            student,
            DefaultRules with { UnverifiedStudentsCanBrowse = false }));
    }

    [Fact]
    public void Verified_students_can_apply_and_post_when_student_posting_is_enabled()
    {
        var student = new AccountAccessContext(
            AccountType.Student,
            VerificationStatus.Verified,
            IsAdministrator: false);

        Assert.True(TaskMateAccessPolicy.CanApply(student));
        Assert.True(TaskMateAccessPolicy.CanPost(student, DefaultRules));
    }

    [Fact]
    public void Faculty_and_organizations_can_post_after_verification_but_cannot_apply_or_browse()
    {
        foreach (var accountType in new[] { AccountType.FacultyStaff, AccountType.Organization })
        {
            var account = new AccountAccessContext(
                accountType,
                VerificationStatus.Verified,
                IsAdministrator: false);

            Assert.True(TaskMateAccessPolicy.CanPost(account, DefaultRules));
            Assert.False(TaskMateAccessPolicy.CanApply(account));
            Assert.False(TaskMateAccessPolicy.CanBrowse(account, DefaultRules));
        }
    }

    [Fact]
    public void Administrators_do_not_use_marketplace_permissions()
    {
        var administrator = new AccountAccessContext(
            AccountType.FacultyStaff,
            VerificationStatus.Verified,
            IsAdministrator: true);

        Assert.False(TaskMateAccessPolicy.CanBrowse(administrator, DefaultRules));
        Assert.False(TaskMateAccessPolicy.CanApply(administrator));
        Assert.False(TaskMateAccessPolicy.CanPost(administrator, DefaultRules));
    }

    [Fact]
    public void Student_posting_can_be_disabled_by_configuration()
    {
        var student = new AccountAccessContext(
            AccountType.Student,
            VerificationStatus.Verified,
            IsAdministrator: false);

        Assert.False(TaskMateAccessPolicy.CanPost(
            student,
            DefaultRules with { StudentsCanPost = false }));
    }
}
