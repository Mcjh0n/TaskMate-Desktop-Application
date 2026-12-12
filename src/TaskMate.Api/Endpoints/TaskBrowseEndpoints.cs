using System.Data.Common;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class TaskBrowseEndpoints
{
    public static IEndpointRouteBuilder MapTaskEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/browse/tasks", BrowseAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/browse/tasks/{taskId:guid}", ShowAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/tasks/mine", MineAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/tasks/mine/{taskId:guid}", MyTaskDetailsAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/tasks", CreateAsync).RequireAuthorization();
        endpoints.MapPut("/api/v1/tasks/{taskId:guid}", UpdateAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/tasks/{taskId:guid}/cancel", CancelAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/admin/tasks", AdminQueueAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/admin/tasks/{taskId:guid}", AdminTaskDetailsAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/admin/tasks/{taskId:guid}/decision", ReviewAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> BrowseAsync(
        string? category, string? workMode, string? search,
        TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanBrowse(user, settings.Value)) return Results.Forbid();

        var query = db.Tasks.Include(task => task.Poster).Where(task => task.Status == "approved");
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(task => task.Category == category);
        if (!string.IsNullOrWhiteSpace(workMode)) query = query.Where(task => task.WorkMode == workMode);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(task => EF.Functions.ILike(task.Title, $"%{term}%")
                || EF.Functions.ILike(task.Description, $"%{term}%"));
        }

        var tasks = await query.OrderByDescending(task => task.CreatedAt)
            .Take(Math.Clamp(settings.Value.Browse.PerPage, 1, 50))
            .ToListAsync(cancellationToken);
        return Results.Ok(tasks.Select(task => TaskApiHelpers.ToSummary(task, settings.Value)));
    }

    private static async Task<IResult> ShowAsync(
        Guid taskId, TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanBrowse(user, settings.Value)) return Results.Forbid();
        var task = await db.Tasks.Include(item => item.Poster)
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || (task.Status != "approved" && task.PosterId != user.Id))
            return Results.NotFound();
        var detail = TaskApiHelpers.ToDetail(task, settings.Value);
        var ratingSummary = await PosterRatingSummaryAsync(task.PosterId, db, settings.Value, cancellationToken);
        return Results.Ok(detail with
        {
            PosterRatingSummary = ratingSummary,
            ReviewNote = task.PosterId == user.Id ? task.ReviewNote : null,
        });
    }

    private static async Task<IResult> MineAsync(
        TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanPost(user, settings.Value)) return Results.Forbid();
        var tasks = await db.Tasks.Include(item => item.Poster)
            .Where(item => item.PosterId == user.Id)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        return Results.Ok(tasks.Select(task => TaskApiHelpers.ToSummary(task, settings.Value)));
    }

    private static async Task<IResult> MyTaskDetailsAsync(
        Guid taskId, TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanPost(user, settings.Value)) return Results.Forbid();
        var task = await db.Tasks.Include(item => item.Poster)
            .SingleOrDefaultAsync(item => item.Id == taskId && item.PosterId == user.Id, cancellationToken);
        if (task is null) return Results.NotFound();
        return Results.Ok(TaskApiHelpers.ToDetail(task, settings.Value) with { ReviewNote = task.ReviewNote });
    }

    private static async Task<IResult> CreateAsync(
        TaskWriteRequest request, TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanPost(user, settings.Value)) return Results.Forbid();
        var errors = TaskApiHelpers.ValidateTask(request, settings.Value);
        if (errors.Count != 0) return Results.ValidationProblem(errors);

        var task = TaskApiHelpers.FromRequest(request, user.Id);
        task.Status = "pending_review";
        db.Tasks.Add(task);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Created($"/api/v1/browse/tasks/{task.Id}", new { task.Id, task.Status });
    }

    private static async Task<IResult> UpdateAsync(
        Guid taskId, TaskWriteRequest request, TaskMateDbContext db,
        ClaimsPrincipal principal, IOptions<TaskMateOptions> settings,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || !TaskApiHelpers.CanPost(user, settings.Value)) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.PosterId != user.Id) return Results.NotFound();
        if (task.Status is not ("rejected" or "changes_requested" or "approved"))
            return Results.Conflict(new { message = "This task cannot be edited in its current state." });
        if (await db.TaskApplications.AnyAsync(item => item.TaskId == taskId
                && (item.Status == "pending" || item.Status == "accepted"), cancellationToken))
            return Results.Conflict(new { message = "Resolve or close active applications before editing this task." });

        var errors = TaskApiHelpers.ValidateTask(request, settings.Value);
        if (errors.Count != 0) return Results.ValidationProblem(errors);
        TaskApiHelpers.CopyRequest(task, request);
        task.Status = "pending_review";
        task.SubmissionRevision++;
        task.ReviewedAt = null;
        task.ReviewedBy = null;
        task.ReviewNote = null;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Results.Conflict(new { message = "This task has a newer submission. Reload it before making changes." });
        }
        return Results.Ok(new { task.Id, task.Status });
    }

    private static async Task<IResult> CancelAsync(
        Guid taskId, TaskMateDbContext db, ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Forbid();
        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null || task.PosterId != user.Id) return Results.NotFound();
        if (task.Status is "completed" or "cancelled" or "removed")
            return Results.Conflict(new { message = "This task is already closed." });
        task.Status = "cancelled";
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { task.Id, task.Status });
    }

    private static async Task<IResult> AdminQueueAsync(
        bool? reviewed, TaskMateDbContext db, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var admin = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var query = reviewed == true
            ? db.Tasks.Where(item => item.Status != "pending_review" &&
                (item.ReviewedAt != null || db.TaskReviewDecisions.Any(review => review.TaskId == item.Id)))
                .OrderByDescending(item => item.ReviewedAt ?? item.CreatedAt)
            : db.Tasks.Where(item => item.Status == "pending_review").OrderBy(item => item.CreatedAt);
        var tasks = await query.ThenBy(item => item.Id)
            .Select(item => new { item.Id, item.Title, item.Category, item.CreatedAt, item.Status, PosterName = item.Poster.Name })
            .ToListAsync(cancellationToken);
        return Results.Ok(tasks);
    }

    private static async Task<IResult> AdminTaskDetailsAsync(
        Guid taskId, TaskMateDbContext db, ClaimsPrincipal principal,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var admin = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var task = await db.Tasks.Include(item => item.Poster)
            .SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken);
        if (task is null) return Results.NotFound();

        var history = await db.TaskReviewDecisions.Where(review => review.TaskId == taskId)
            .OrderByDescending(review => review.SubmissionRevision)
            .Select(review => new TaskReviewDecisionResponse(
                review.SubmissionRevision, review.Decision, review.Reviewer.Name, review.ReviewedAt, review.Note))
            .ToArrayAsync(cancellationToken);
        return Results.Ok(TaskApiHelpers.ToDetail(task, settings.Value) with
        {
            ReviewNote = task.ReviewNote,
            SubmissionRevision = task.SubmissionRevision,
            ReviewHistory = history,
        });
    }

    private static async Task<IResult> ReviewAsync(
        Guid taskId, TaskReviewRequest request, TaskMateDbContext db,
        ClaimsPrincipal principal, TaskMateNotifications notifications, ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var admin = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var task = await db.Tasks.Where(item => item.Id == taskId)
            .Select(item => new { item.PosterId, item.Status, item.SubmissionRevision })
            .SingleOrDefaultAsync(cancellationToken);
        if (task is null) return Results.NotFound();
        if (task.Status != "pending_review")
            return Results.Conflict(new { message = "Only a pending task can be reviewed." });
        if (request.SubmissionRevision is { } revision && revision != task.SubmissionRevision)
            return Results.Conflict(new { message = "This task was resubmitted. Open the latest submission before reviewing it." });

        var decision = request.Decision?.Trim().ToLowerInvariant();
        if (decision is not ("approve" or "reject" or "request_changes"))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["decision"] = ["Choose approve, reject, or request_changes."] });
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (decision != "approve" && note is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = ["Add a brief reason for this decision."] });
        if (note?.Length > TaskReviewDecision.MaxNoteLength)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["note"] = [$"Keep the reason to {TaskReviewDecision.MaxNoteLength} characters or fewer."] });

        var status = decision switch
        {
            "approve" => "approved",
            "reject" => "rejected",
            _ => "changes_requested",
        };
        var reviewedAt = DateTimeOffset.UtcNow;
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            var updated = await db.Tasks
                .Where(item => item.Id == taskId && item.Status == "pending_review" && item.SubmissionRevision == task.SubmissionRevision)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(item => item.Status, status)
                    .SetProperty(item => item.ReviewedBy, admin.Id)
                    .SetProperty(item => item.ReviewedAt, reviewedAt)
                    .SetProperty(item => item.ReviewNote, note), cancellationToken);
            if (updated == 0)
                return Results.Conflict(new { message = "This task changed while you were reviewing it. Refresh before trying again." });

            db.TaskReviewDecisions.Add(new TaskReviewDecision
            {
                Id = Guid.NewGuid(),
                TaskId = taskId,
                SubmissionRevision = task.SubmissionRevision,
                ReviewerId = admin.Id,
                Decision = decision,
                ReviewedAt = reviewedAt,
                Note = note,
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            return Results.Problem("The review could not be confirmed. Refresh the task before trying again.",
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }

        try
        {
            await notifications.SendAsync(task.PosterId, "task.reviewed", $"/tasks/{taskId}",
                taskId: taskId, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            loggerFactory.CreateLogger("TaskModeration").LogWarning(
                "The review was recorded, but the task-reviewed notification could not be saved for task {TaskId}.", taskId);
        }
        return Results.Ok(new { Id = taskId, Status = status, ReviewNote = note });
    }

    private static async Task<PosterRatingSummaryResponse> PosterRatingSummaryAsync(
        Guid posterId, TaskMateDbContext db, TaskMateOptions options, CancellationToken cancellationToken)
    {
        var ratings = db.Ratings.Where(rating => rating.RateeId == posterId && !rating.IsHidden);
        if (!string.Equals(options.Ratings.Visibility, "immediate", StringComparison.OrdinalIgnoreCase))
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(options.Ratings.WindowDays, 1, 365));
            ratings = ratings.Where(rating =>
                db.Ratings.Any(other => other.AgreementId == rating.AgreementId && other.RaterId != rating.RaterId && !other.IsHidden)
                || db.TaskCompletions.Any(completion => completion.AgreementId == rating.AgreementId
                    && completion.CompletedAt != null && completion.CompletedAt <= cutoff));
        }

        var scores = await ratings.Select(rating => rating.OverallExperience).ToArrayAsync(cancellationToken);
        decimal? average = scores.Length >= Math.Clamp(options.Ratings.MinCountForAverage, 1, 50)
            ? decimal.Round((decimal)scores.Average(), 2)
            : null;
        return new PosterRatingSummaryResponse(average, scores.Length);
    }
}

