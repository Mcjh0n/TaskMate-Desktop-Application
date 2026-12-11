namespace TaskMate.Infrastructure.Reports;

/// <summary>Evidence file metadata; the stored path is never exposed in a response.</summary>
public sealed class TaskMateReportEvidence
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public Guid UploadedBy { get; set; }
    public string OriginalName { get; set; } = string.Empty;
    public string StoredPath { get; set; } = string.Empty;
    public string Mime { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
