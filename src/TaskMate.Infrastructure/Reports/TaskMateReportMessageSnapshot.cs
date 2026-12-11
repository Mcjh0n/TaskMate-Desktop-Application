namespace TaskMate.Infrastructure.Reports;

/// <summary>Frozen message context for a report; it is not a conversation browse record.</summary>
public sealed class TaskMateReportMessageSnapshot
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Guid MessageId { get; set; }
    public Guid SenderId { get; set; }
    public string SenderDisplayName { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset SentAt { get; set; }
    public bool IsReportedMessage { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
