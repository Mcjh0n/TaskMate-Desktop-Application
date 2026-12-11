using TaskMate.Infrastructure.Identity;

namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskMateApplication
{
    public Guid Id { get; set; }
    public Guid TaskId { get; set; }
    public Guid ApplicantId { get; set; }
    public string Message { get; set; } = string.Empty;
    public decimal? ProposedAmount { get; set; }
    public bool CheckedVerificationBadge { get; set; }
    public bool CheckedRatingSummary { get; set; }
    public string Status { get; set; } = "pending";
    public DateTimeOffset AppliedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? RespondedAt { get; set; }
    public TaskPosting Task { get; set; } = null!;
    public TaskMateUser Applicant { get; set; } = null!;
    public TaskMateAgreement? Agreement { get; set; }
    public Conversation? Conversation { get; set; }
}

