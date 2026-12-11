using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Identity;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class RatingEndpoints
{
    public static IEndpointRouteBuilder MapRatingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/ratings/pending", PendingAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/agreements/{agreementId:guid}/ratings", ForAgreementAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/agreements/{agreementId:guid}/ratings", SubmitAsync).RequireAuthorization();
        endpoints.MapGet("/api/v1/admin/ratings", AdminListAsync).RequireAuthorization();
        endpoints.MapPost("/api/v1/admin/ratings/{ratingId:guid}/moderation", ModerateAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> PendingAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || user.IsAdministrator || user.VerificationStatus != Domain.Access.VerificationStatus.Verified)
            return Results.Forbid();
        var windowDays = Math.Clamp(settings.Value.Ratings.WindowDays, 1, 365);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-windowDays);
        var agreements = await db.Agreements.Where(agreement =>
                (agreement.PosterId == user.Id || agreement.StudentId == user.Id)
                && agreement.Status == "agreed"
                && db.Tasks.Any(task => task.Id == agreement.TaskId && task.Status == "completed")
                && db.TaskCompletions.Any(completion => completion.AgreementId == agreement.Id
                    && completion.CompletedAt != null && completion.CompletedAt >= cutoff)
                && !db.Ratings.Any(rating => rating.AgreementId == agreement.Id && rating.RaterId == user.Id))
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);

        var taskIds = agreements.Select(item => item.TaskId).Distinct().ToArray();
        var tasks = await db.Tasks.Where(item => taskIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var otherIds = agreements.Select(item => item.PosterId == user.Id ? item.StudentId : item.PosterId).Distinct().ToArray();
        var people = await db.Users.Where(item => otherIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);
        var agreementIds = agreements.Select(item => item.Id).ToArray();
        var completedAt = await db.TaskCompletions.Where(item => agreementIds.Contains(item.AgreementId))
            .ToDictionaryAsync(item => item.AgreementId, item => item.CompletedAt, cancellationToken);

        return Results.Ok(agreements.Select(agreement =>
        {
            var otherId = agreement.PosterId == user.Id ? agreement.StudentId : agreement.PosterId;
            var direction = agreement.PosterId == user.Id ? "poster_to_student" : "student_to_poster";
            var remaining = completedAt.GetValueOrDefault(agreement.Id)?.AddDays(windowDays) ?? DateTimeOffset.UtcNow;
            var daysLeft = Math.Max(0, (int)Math.Ceiling((remaining - DateTimeOffset.UtcNow).TotalDays));
            return new PendingRatingResponse(
                agreement.Id, agreement.TaskId, tasks[agreement.TaskId].Title,
                DisplayName(people[otherId]), direction, daysLeft);
        }));
    }

    private static async Task<IResult> ForAgreementAsync(
        Guid agreementId, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.IsAdministrator
            || (user.Id != agreement.PosterId && user.Id != agreement.StudentId)) return Results.Forbid();

        var ratings = await db.Ratings.Where(rating => rating.AgreementId == agreementId)
            .Include(rating => rating.Scores).OrderBy(rating => rating.CreatedAt).ToListAsync(cancellationToken);
        var visible = new List<TaskMateRating>();
        foreach (var rating in ratings)
        {
            if (rating.IsHidden && rating.RaterId != user.Id) continue;
            if (rating.RaterId != user.Id && !await IsOtherRatingVisibleAsync(rating, db, settings.Value.Ratings, cancellationToken))
                continue;
            visible.Add(rating);
        }
        var ids = visible.Select(item => item.RaterId).Concat(visible.Select(item => item.RateeId)).Distinct().ToArray();
        var names = (await db.Users.Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken))
            .ToDictionary(item => item.Id, DisplayName);
        return Results.Ok(visible.Select(rating => ToResponse(rating, names)));
    }

    private static async Task<IResult> SubmitAsync(
        Guid agreementId, SubmitRatingRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        TaskMateNotifications notifications, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        var agreement = await db.Agreements.SingleOrDefaultAsync(item => item.Id == agreementId, cancellationToken);
        if (agreement is null) return Results.NotFound();
        if (user is null || user.IsAdministrator
            || (user.Id != agreement.PosterId && user.Id != agreement.StudentId)
            || user.VerificationStatus != Domain.Access.VerificationStatus.Verified) return Results.Forbid();

        var task = await db.Tasks.SingleOrDefaultAsync(item => item.Id == agreement.TaskId, cancellationToken);
        var completion = await db.TaskCompletions.SingleOrDefaultAsync(item => item.AgreementId == agreement.Id, cancellationToken);
        if (agreement.Status != "agreed" || task?.Status != "completed" || completion?.CompletedAt is null)
            return Results.Conflict(new { message = "Ratings are available after the task is completed." });
        var windowDays = Math.Clamp(settings.Value.Ratings.WindowDays, 1, 365);
        if (completion.CompletedAt.Value.AddDays(windowDays) < DateTimeOffset.UtcNow)
            return Results.Conflict(new { message = "The rating window for this agreement has closed." });
        if (await db.Ratings.AnyAsync(item => item.AgreementId == agreement.Id && item.RaterId == user.Id, cancellationToken))
            return Results.Conflict(new { message = "You have already submitted a rating for this agreement." });

        var direction = user.Id == agreement.PosterId ? "poster_to_student" : "student_to_poster";
        if (request.OverallExperience is < 1 or > 5)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["overallExperience"] = ["Choose 1 to 5 stars."] });
        var scores = request.Scores ?? [];
        if (scores.Length > 0)
        {
            var dimensions = settings.Value.Ratings.Dimensions.GetValueOrDefault(direction) ?? [];
            if (scores.Length != dimensions.Count
                || scores.Any(item => item is null || string.IsNullOrEmpty(item.Dimension)
                    || !dimensions.ContainsKey(item.Dimension) || item.Score is < 1 or > 5)
                || scores.Select(item => item.Dimension).Distinct(StringComparer.Ordinal).Count() != dimensions.Count)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["scores"] = ["Rate every available category from 1 to 5."] });
        }
        var commentLimit = Math.Clamp(settings.Value.Ratings.CommentMaxLength, 0, 5000);
        if (request.Comment?.Trim().Length > commentLimit)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["comment"] = [$"Keep the comment to {commentLimit} characters or fewer."] });

        var rateeId = user.Id == agreement.PosterId ? agreement.StudentId : agreement.PosterId;
        var rating = new TaskMateRating
        {
            Id = Guid.NewGuid(), AgreementId = agreement.Id, TaskId = agreement.TaskId,
            RaterId = user.Id, RateeId = rateeId, Direction = direction,
            OverallExperience = request.OverallExperience,
            Comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
            Scores = scores.Select(item => new TaskMateRatingScore
            {
                Id = Guid.NewGuid(), Dimension = item.Dimension, Score = item.Score,
            }).ToList(),
        };
        db.Ratings.Add(rating);
        await db.SaveChangesAsync(cancellationToken);

        var otherRatingExists = await db.Ratings.AnyAsync(
            item => item.AgreementId == agreement.Id && item.RaterId != user.Id && !item.IsHidden, cancellationToken);
        if (otherRatingExists)
        {
            await notifications.SendAsync(agreement.PosterId, "rating.visible", $"/agreements/{agreement.Id}",
                taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
            await notifications.SendAsync(agreement.StudentId, "rating.visible", $"/agreements/{agreement.Id}",
                taskId: agreement.TaskId, agreementId: agreement.Id, cancellationToken: cancellationToken);
        }
        return Results.Created($"/api/v1/agreements/{agreement.Id}/ratings", new { rating.Id });
    }

    private static async Task<IResult> AdminListAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var admin = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        var ratings = await db.Ratings.Include(item => item.Scores)
            .OrderByDescending(item => item.CreatedAt).Take(100).ToListAsync(cancellationToken);
        var ids = ratings.Select(item => item.RaterId).Concat(ratings.Select(item => item.RateeId)).Distinct().ToArray();
        var names = (await db.Users.Where(item => ids.Contains(item.Id)).ToListAsync(cancellationToken))
            .ToDictionary(item => item.Id, DisplayName);
        return Results.Ok(ratings.Select(item => ToResponse(item, names)));
    }

    private static async Task<IResult> ModerateAsync(
        Guid ratingId, RatingModerationRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var admin = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (admin is null || !admin.IsAdministrator) return Results.Forbid();
        if (request.Hide && (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 1000))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Add a moderation reason of no more than 1000 characters."] });
        var rating = await db.Ratings.SingleOrDefaultAsync(item => item.Id == ratingId, cancellationToken);
        if (rating is null) return Results.NotFound();
        rating.IsHidden = request.Hide;
        rating.HiddenBy = request.Hide ? admin.Id : null;
        rating.HiddenAt = request.Hide ? DateTimeOffset.UtcNow : null;
        rating.HiddenReason = request.Hide ? request.Reason!.Trim() : null;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { rating.Id, rating.IsHidden });
    }

    private static async Task<bool> IsOtherRatingVisibleAsync(
        TaskMateRating rating, TaskMateDbContext db, RatingOptions settings, CancellationToken cancellationToken)
    {
        if (string.Equals(settings.Visibility, "immediate", StringComparison.OrdinalIgnoreCase)) return true;
        if (await db.Ratings.AnyAsync(item => item.AgreementId == rating.AgreementId
            && item.RaterId != rating.RaterId && !item.IsHidden, cancellationToken)) return true;
        var cutoff = DateTimeOffset.UtcNow.AddDays(-Math.Clamp(settings.WindowDays, 1, 365));
        return await db.TaskCompletions.AnyAsync(item => item.AgreementId == rating.AgreementId
            && item.CompletedAt != null && item.CompletedAt <= cutoff, cancellationToken);
    }

    private static RatingResponse ToResponse(TaskMateRating rating, IReadOnlyDictionary<Guid, string> names) => new(
        rating.Id, rating.AgreementId, rating.TaskId, rating.RaterId, names.GetValueOrDefault(rating.RaterId, "Participant"),
        rating.RateeId, names.GetValueOrDefault(rating.RateeId, "Participant"), rating.Direction,
        rating.OverallExperience, rating.Comment, rating.IsHidden, rating.CreatedAt,
        rating.Scores.OrderBy(item => item.Dimension).Select(item => new RatingScoreResponse(item.Dimension, item.Score)).ToArray());

    private static string DisplayName(TaskMateUser user) =>
        user.AccountType == Domain.Access.AccountType.Organization ? user.OrganizationName ?? user.Name : user.Name;
}
