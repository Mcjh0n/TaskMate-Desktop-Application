namespace TaskMate.Domain.Access;

public sealed record AccountAccessContext(
    AccountType AccountType,
    VerificationStatus VerificationStatus,
    bool IsAdministrator);
