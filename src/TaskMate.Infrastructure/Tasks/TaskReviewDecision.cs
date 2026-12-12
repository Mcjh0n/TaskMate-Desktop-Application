using TaskMate.Infrastructure.Identity;

namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskReviewDecision
{
    public const int MaxNoteLength = 2000;

    public Guid Id { get; init; }
    public Guid TaskId { get; init; }
    public Guid ReviewerId { get; init; }
    public int SubmissionRevision { get; init; }
    public required string Decision { get; init; }
    public DateTimeOffset ReviewedAt { get; init; }
    public string? Note { get; init; }
    public TaskMateUser Reviewer { get; private set; } = null!;
}
