namespace TaskMate.Infrastructure.Tasks;

/// <summary>
/// Immutable negotiated terms. Changes create a new version.
/// </summary>
public sealed class AgreementVersion
{
    public Guid Id { get; set; }
    public Guid AgreementId { get; set; }
    public int VersionNumber { get; set; }
    public Guid ProposedBy { get; set; }
    public string Deliverables { get; set; } = string.Empty;
    public string Terms { get; set; } = string.Empty;
    public decimal FinalAmount { get; set; }
    public DateOnly? StartDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string WorkMode { get; set; } = string.Empty;
    public string? WorkplaceName { get; set; }
    public string? WorkplaceAddress { get; set; }
    public string PaymentArrangement { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public TaskMateAgreement Agreement { get; set; } = null!;
}
