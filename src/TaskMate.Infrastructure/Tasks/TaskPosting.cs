using TaskMate.Infrastructure.Identity;

namespace TaskMate.Infrastructure.Tasks;

public sealed class TaskPosting
{
    public Guid Id { get; set; }
    public Guid PosterId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string WorkType { get; set; } = "one_time_gig";
    public string Description { get; set; } = string.Empty;
    public string? RequiredActivities { get; set; }
    public string? Deliverables { get; set; }
    public decimal? EstimatedDurationHours { get; set; }
    public string? SkillRequirements { get; set; }
    public string Complexity { get; set; } = "medium";
    public decimal? Budget { get; set; }
    public bool BudgetToBeDiscussed { get; set; }
    public string? PayTiming { get; set; }
    public string? PayTimingNote { get; set; }
    public string WorkMode { get; set; } = "onsite";
    public string? WorkplaceName { get; set; }
    public string? WorkplaceAddress { get; set; }
    public DateOnly? Deadline { get; set; }
    public string[] ScheduleDays { get; set; } = [];
    public TimeOnly? ScheduleStartTime { get; set; }
    public TimeOnly? ScheduleEndTime { get; set; }
    public string? ScheduleNote { get; set; }
    public bool ScheduleFlexible { get; set; }
    public bool ScheduleToBeDiscussed { get; set; }
    public bool? CanHoursChange { get; set; }
    public string Status { get; set; } = "pending_review";
    public int SubmissionRevision { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedAt { get; set; }
    public Guid? ReviewedBy { get; set; }
    public string? ReviewNote { get; set; }
    public Guid? AcceptedApplicationId { get; set; }
    public TaskMateUser Poster { get; set; } = null!;
    public ICollection<TaskMateApplication> Applications { get; set; } = new List<TaskMateApplication>();

    public bool IsScheduleToBeDiscussed =>
        !ScheduleFlexible
        && (ScheduleToBeDiscussed
            || ScheduleDays.Length == 0
            || ScheduleStartTime is null
            || ScheduleEndTime is null);

    public bool IsBudgetToBeDiscussed => BudgetToBeDiscussed || Budget is null;
    public bool IsPayTimingToBeDiscussed => string.IsNullOrWhiteSpace(PayTiming) || PayTiming == "to_be_discussed";
}

