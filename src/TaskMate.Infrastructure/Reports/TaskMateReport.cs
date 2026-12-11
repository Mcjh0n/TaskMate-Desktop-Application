namespace TaskMate.Infrastructure.Reports;

public sealed class TaskMateReport
{
    public Guid Id { get; set; }
    public Guid ReporterId { get; set; }
    public Guid ReportedUserId { get; set; }
    public Guid TaskId { get; set; }
    public Guid? AgreementId { get; set; }
    public Guid? ReportedMessageId { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Priority { get; set; } = "normal";
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "open";
    public string? Outcome { get; set; }
    public string? AdminNote { get; set; }
    public Guid? ReviewedBy { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
    public DateTimeOffset? EscalatedAt { get; set; }
    public Guid? EscalatedBy { get; set; }
    public string? EscalationNote { get; set; }
    public string? ResolutionMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
