namespace TaskMate.Domain.Scheduling;

public sealed record ClassScheduleBlock(
    string Day,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string? Label = null);
