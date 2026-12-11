using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TaskMate.Api.Endpoints;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Services;

public static class TaskApiHelpers
{
    public static Task<TaskMateUser?> CurrentUserAsync(
        ClaimsPrincipal principal,
        TaskMateDbContext db,
        CancellationToken cancellationToken) =>
        AuthEndpoints.CurrentUserAsync(principal, db, cancellationToken);

    public static bool CanBrowse(TaskMateUser user, TaskMateOptions options) =>
        TaskMateAccessPolicy.CanBrowse(Context(user), options.ToAccessRules());

    public static bool CanApply(TaskMateUser user) =>
        TaskMateAccessPolicy.CanApply(Context(user));

    public static bool CanPost(TaskMateUser user, TaskMateOptions options) =>
        TaskMateAccessPolicy.CanPost(Context(user), options.ToAccessRules());

    public static Dictionary<string, string[]> ValidateTask(TaskWriteRequest request, TaskMateOptions options)
    {
        var errors = new Dictionary<string, string[]>();
        void Add(string key, string message) => errors[key] = [message];

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 160)
            Add("title", "Enter a task title of no more than 160 characters.");
        if (!options.Categories.ContainsKey(request.Category))
            Add("category", "Choose a task category.");
        if (!options.WorkTypes.ContainsKey(request.WorkType))
            Add("workType", "Choose a work type.");
        if (string.IsNullOrWhiteSpace(request.Description) || request.Description.Trim().Length > 5000)
            Add("description", "Enter a description of no more than 5000 characters.");
        if (!options.WorkModes.ContainsKey(request.WorkMode))
            Add("workMode", "Choose a work mode.");
        if (request.Budget is < 0 or > 1_000_000)
            Add("budget", "Enter a valid budget amount.");
        if (request.Budget is null && !request.BudgetToBeDiscussed)
            Add("budget", "Choose whether the budget is to be discussed.");
        if (!options.PayTimings.ContainsKey(request.PayTiming ?? string.Empty))
            Add("payTiming", "Choose a payment timing or mark it to be discussed.");
        if (!request.ScheduleFlexible && !request.ScheduleToBeDiscussed
            && (request.ScheduleDays.Length == 0
                || request.ScheduleStartTime is null
                || request.ScheduleEndTime is null
                || request.ScheduleEndTime <= request.ScheduleStartTime))
            Add("schedule", "Add valid work days and times, choose flexible hours, or mark the schedule to be discussed.");
        if (request.WorkMode is "onsite" or "hybrid"
            && (string.IsNullOrWhiteSpace(request.WorkplaceName) || string.IsNullOrWhiteSpace(request.WorkplaceAddress)))
            Add("workplace", "Enter the workplace name and address for onsite or hybrid work.");
        if (request.EstimatedDurationHours is < 0 or > 1000)
            Add("estimatedDurationHours", "Enter an estimated duration of zero to 1000 hours.");
        if (request.ScheduleDays.Any(day => !options.DaysOfWeek.ContainsKey(day)))
            Add("scheduleDays", "Choose valid days of the week.");

        return errors;
    }

    public static TaskPosting FromRequest(TaskWriteRequest request, Guid posterId)
    {
        var task = new TaskPosting { Id = Guid.NewGuid(), PosterId = posterId };
        CopyRequest(task, request);
        return task;
    }

    public static void CopyRequest(TaskPosting task, TaskWriteRequest request)
    {
        task.Title = request.Title.Trim();
        task.Category = request.Category;
        task.WorkType = request.WorkType;
        task.Description = request.Description.Trim();
        task.RequiredActivities = Clean(request.RequiredActivities);
        task.Deliverables = Clean(request.Deliverables);
        task.EstimatedDurationHours = request.EstimatedDurationHours;
        task.SkillRequirements = Clean(request.SkillRequirements);
        task.Complexity = request.Complexity;
        task.Budget = request.Budget;
        task.BudgetToBeDiscussed = request.BudgetToBeDiscussed;
        task.PayTiming = request.PayTiming;
        task.PayTimingNote = Clean(request.PayTimingNote);
        task.WorkMode = request.WorkMode;
        task.WorkplaceName = Clean(request.WorkplaceName);
        task.WorkplaceAddress = Clean(request.WorkplaceAddress);
        task.Deadline = request.Deadline;
        task.ScheduleDays = request.ScheduleFlexible || request.ScheduleToBeDiscussed ? [] : request.ScheduleDays;
        task.ScheduleStartTime = request.ScheduleFlexible || request.ScheduleToBeDiscussed ? null : request.ScheduleStartTime;
        task.ScheduleEndTime = request.ScheduleFlexible || request.ScheduleToBeDiscussed ? null : request.ScheduleEndTime;
        task.ScheduleNote = Clean(request.ScheduleNote);
        task.ScheduleFlexible = request.ScheduleFlexible;
        task.ScheduleToBeDiscussed = request.ScheduleToBeDiscussed;
        task.CanHoursChange = request.CanHoursChange;
    }

    public static TaskSummaryResponse ToSummary(TaskPosting task, TaskMateOptions options)
    {
        var posterName = task.Poster.AccountType == AccountType.Organization
            ? task.Poster.OrganizationName ?? task.Poster.Name
            : task.Poster.Name;
        var payLabel = task.PayTiming is not null
            && options.PayTimings.TryGetValue(task.PayTiming, out var label)
                ? label
                : options.PayTimings.GetValueOrDefault("to_be_discussed", "To be discussed");

        return new TaskSummaryResponse(
            task.Id,
            task.Title,
            task.Category,
            options.Categories.GetValueOrDefault(task.Category, task.Category),
            task.WorkType,
            options.WorkTypes.GetValueOrDefault(task.WorkType, task.WorkType),
            task.Description,
            task.Budget,
            task.IsBudgetToBeDiscussed,
            payLabel,
            task.IsPayTimingToBeDiscussed,
            task.WorkMode,
            options.WorkModes.GetValueOrDefault(task.WorkMode, task.WorkMode),
            task.Deadline,
            task.Status,
            posterName,
            options.UserTypes.GetValueOrDefault(task.Poster.AccountType.ToString(), task.Poster.AccountType.ToString()),
            task.Poster.VerificationStatus.ToString(),
            task.CreatedAt);
    }

    public static TaskDetailResponse ToDetail(TaskPosting task, TaskMateOptions options)
    {
        string? scheduleSummary = null;
        if (task.ScheduleFlexible)
        {
            scheduleSummary = "Flexible / self-paced before deadline";
        }
        else if (!task.IsScheduleToBeDiscussed)
        {
            var days = options.DaysOfWeek.Where(pair => task.ScheduleDays.Contains(pair.Key))
                .Select(pair => pair.Value);
            scheduleSummary = string.Join(", ", days)
                + " · "
                + task.ScheduleStartTime?.ToString("h:mm tt", CultureInfo.InvariantCulture)
                + "–"
                + task.ScheduleEndTime?.ToString("h:mm tt", CultureInfo.InvariantCulture);
        }

        return new TaskDetailResponse(
            ToSummary(task, options),
            task.RequiredActivities,
            task.Deliverables,
            task.EstimatedDurationHours,
            task.SkillRequirements,
            task.Complexity,
            task.PayTimingNote,
            task.WorkplaceName,
            task.WorkplaceAddress,
            task.ScheduleDays,
            task.ScheduleStartTime,
            task.ScheduleEndTime,
            scheduleSummary,
            task.ScheduleNote,
            task.ScheduleFlexible,
            task.IsScheduleToBeDiscussed,
            task.CanHoursChange,
            task.Poster.CreatedAt.ToString("yyyy-MM-dd"))
        {
            PayTiming = task.PayTiming,
        };
    }

    private static AccountAccessContext Context(TaskMateUser user) =>
        new(user.AccountType, user.VerificationStatus, user.IsAdministrator);

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

