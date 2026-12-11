namespace TaskMate.Infrastructure.Reports;

/// <summary>Statements are append-only.</summary>
public sealed class TaskMateReportStatement
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Guid UserId { get; set; }
    public string Role { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
