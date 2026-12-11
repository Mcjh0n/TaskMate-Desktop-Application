namespace TaskMate.Infrastructure.Tasks;

/// <summary>
/// Append-only record of payment status; TaskMate never processes money.
/// </summary>
public sealed class PaymentEvent
{
    public Guid Id { get; set; }
    public Guid AgreementId { get; set; }
    public Guid ActorId { get; set; }
    public string Event { get; set; } = string.Empty;
    public decimal? Amount { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string? Method { get; set; }
    public string? Note { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TaskMateAgreement Agreement { get; set; } = null!;
}

