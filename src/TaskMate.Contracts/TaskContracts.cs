namespace TaskMate.Contracts;

public sealed record TaskWriteRequest(
    string Title, string Category, string WorkType, string Description,
    string? RequiredActivities, string? Deliverables, decimal? EstimatedDurationHours,
    string? SkillRequirements, string Complexity, decimal? Budget, bool BudgetToBeDiscussed,
    string? PayTiming, string? PayTimingNote, string WorkMode, string? WorkplaceName,
    string? WorkplaceAddress, DateOnly? Deadline, string[] ScheduleDays,
    TimeOnly? ScheduleStartTime, TimeOnly? ScheduleEndTime, string? ScheduleNote,
    bool ScheduleFlexible, bool ScheduleToBeDiscussed, bool? CanHoursChange);

public sealed record TaskSummaryResponse(
    Guid Id, string Title, string Category, string CategoryLabel, string WorkType,
    string WorkTypeLabel, string Description, decimal? Budget, bool BudgetToBeDiscussed,
    string? PayTimingLabel, bool PayTimingToBeDiscussed, string WorkMode,
    string WorkModeLabel, DateOnly? Deadline, string Status, string PosterName,
    string PosterAccountType, string PosterVerificationStatus, DateTimeOffset CreatedAt);

public sealed record TaskDetailResponse(
    TaskSummaryResponse Task, string? RequiredActivities, string? Deliverables,
    decimal? EstimatedDurationHours, string? SkillRequirements, string Complexity,
    string? PayTimingNote, string? WorkplaceName, string? WorkplaceAddress,
    string[] ScheduleDays, TimeOnly? ScheduleStartTime, TimeOnly? ScheduleEndTime,
    string? ScheduleSummary, string? ScheduleNote, bool ScheduleFlexible,
    bool ScheduleToBeDiscussed, bool? CanHoursChange, string PosterMemberSince)
{
    public PosterRatingSummaryResponse PosterRatingSummary { get; init; } = new(null, 0);
    public string? PayTiming { get; init; }
    public string? ReviewNote { get; init; }
    public int? SubmissionRevision { get; init; }
    public TaskReviewDecisionResponse[] ReviewHistory { get; init; } = [];
}

public sealed record ApplyToTaskRequest(
    string Message, decimal? ProposedAmount, bool CheckedVerificationBadge, bool CheckedRatingSummary);

public sealed record TaskApplicationResponse(
    Guid Id, Guid TaskId, string TaskTitle, string Status, string Message,
    decimal? ProposedAmount, DateTimeOffset AppliedAt, string ApplicantName);

public sealed record ClassScheduleBlockRequest(string Day, TimeOnly StartTime, TimeOnly EndTime, string? Label);
public sealed record SaveClassScheduleRequest(ClassScheduleBlockRequest[] Blocks);
public sealed record ClassScheduleResponse(string Day, TimeOnly StartTime, TimeOnly EndTime, string? Label);
public sealed record TaskReviewRequest(string Decision, string? Note = null, int? SubmissionRevision = null);
public sealed record TaskReviewDecisionResponse(
    int SubmissionRevision, string Decision, string ReviewerName, DateTimeOffset ReviewedAt, string? Note);

public sealed record TaskMateOption(string Key, string Label);

public sealed record TaskMateConfigurationResponse(
    TaskMateOption[] UserTypes,
    TaskMateOption[] Categories,
    TaskMateOption[] WorkModes,
    TaskMateOption[] WorkTypes,
    TaskMateOption[] PayTimings,
    TaskMateOption[] DaysOfWeek,
    TaskMateOption[] PaymentMethods,
    bool RequireInstitutionalEmail,
    bool StudentsCanPost,
    bool UnverifiedStudentsCanBrowse,
    bool AutoVerifyInstitutionalEmail,
    int NotificationsPollSeconds,
    TaskMateOption[] PosterToStudentRatingDimensions,
    TaskMateOption[] StudentToPosterRatingDimensions,
    int RatingWindowDays,
    string RatingVisibility,
    int RatingMinCountForAverage,
    TaskMateOption[] ReportTypes,
    TaskMateOption[] ReportDecisions,
    TaskMateOption[] ReportOutcomes,
    string[] ReportEvidenceExtensions,
    int ReportEvidenceMaxFiles,
    long ReportEvidenceMaxBytes)
{
    public TaskMateOption[] FacultyDepartments { get; init; } = [];
    public TaskMateOption[] StudentPrograms { get; init; } = [];
    public string[] InstitutionalEmailDomains { get; init; } = ["cmu.edu.ph"];
}

public sealed record PosterRatingSummaryResponse(decimal? Average, int Count);
