namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskMateAgreement
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid PosterId { get; set; }
    public Guid StudentId { get; set; }
    public Guid? CurrentVersionId { get; set; }
    public string Status { get; set; } = "negotiating";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LockedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public string? CancellationReason { get; set; }
    public ICollection<AgreementVersion> Versions { get; set; } = new List<AgreementVersion>();
    public TaskCompletion? Completion { get; set; }
    public ICollection<PaymentEvent> PaymentEvents { get; set; } = new List<PaymentEvent>();
    public ICollection<TaskMateRating> Ratings { get; set; } = new List<TaskMateRating>();
}
