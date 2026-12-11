namespace TaskMate.Infrastructure.Tasks;

/// <summary>Submitted ratings are immutable except for administrator moderation fields.</summary>
public sealed class TaskMateRating
{
    public Guid Id { get; set; }
    public Guid AgreementId { get; set; }
    public Guid TaskId { get; set; }
    public Guid RaterId { get; set; }
    public Guid RateeId { get; set; }
    public string Direction { get; set; } = string.Empty;
    public int OverallExperience { get; set; }
    public string? Comment { get; set; }
    public bool IsHidden { get; set; }
    public Guid? HiddenBy { get; set; }
    public DateTimeOffset? HiddenAt { get; set; }
    public string? HiddenReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public ICollection<TaskMateRatingScore> Scores { get; set; } = new List<TaskMateRatingScore>();
}
