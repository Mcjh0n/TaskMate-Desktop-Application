namespace TaskMate.Domain.Access;

/// <summary>
/// Central role and verification checks shared by API use cases.
/// Verification and review inform access; they do not guarantee safety or trustworthiness.
/// </summary>
public static class TaskMateAccessPolicy
{
    public static bool CanBrowse(AccountAccessContext account, TaskMateAccessRules rules) =>
        !account.IsAdministrator
        && account.AccountType == AccountType.Student
        && (account.VerificationStatus == VerificationStatus.Verified
            || rules.UnverifiedStudentsCanBrowse);

    public static bool CanApply(AccountAccessContext account) =>
        !account.IsAdministrator
        && account.AccountType == AccountType.Student
        && account.VerificationStatus == VerificationStatus.Verified;

    public static bool CanPost(AccountAccessContext account, TaskMateAccessRules rules) =>
        !account.IsAdministrator
        && account.VerificationStatus == VerificationStatus.Verified
        && (account.AccountType is AccountType.FacultyStaff or AccountType.Organization
            || (account.AccountType == AccountType.Student && rules.StudentsCanPost));
}
