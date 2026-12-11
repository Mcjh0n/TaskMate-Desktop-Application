namespace TaskMate.Infrastructure.Tasks;

public sealed class AgreementConfirmation
{
    public Guid Id { get; set; }
    public Guid AgreementVersionId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset ConfirmedAt { get; set; } = DateTimeOffset.UtcNow;
    public AgreementVersion AgreementVersion { get; set; } = null!;
}
