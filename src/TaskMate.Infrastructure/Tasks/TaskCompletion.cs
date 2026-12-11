namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskCompletion
{
    public Guid Id { get; set; }
    public Guid AgreementId { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public Guid? CompletedBy { get; set; }
    public string? DeliveredNote { get; set; }
    public string? CompletionNote { get; set; }
    public TaskMateAgreement Agreement { get; set; } = null!;
}

