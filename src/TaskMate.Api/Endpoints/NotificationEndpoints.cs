using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Api.Endpoints;

public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var notifications = endpoints.MapGroup("/api/v1/notifications").RequireAuthorization();
        notifications.MapGet("/summary", SummaryAsync);
        notifications.MapPost("/read-all", MarkAllReadAsync);
        notifications.MapPost("/{notificationId:guid}/read", MarkReadAsync);
        return endpoints;
    }

    private static async Task<IResult> SummaryAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, IOptions<TaskMateOptions> settings,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();
        var unreadCount = await db.Notifications.CountAsync(
            item => item.UserId == user.Id && item.ReadAt == null, cancellationToken);
        var take = Math.Clamp(settings.Value.Notifications.PerPage, 1, 50);
        var items = await db.Notifications.Where(item => item.UserId == user.Id)
            .OrderByDescending(item => item.CreatedAt).Take(take)
            .Select(item => new NotificationResponse(
                item.Id, item.Event, item.Title, item.Body, item.LocalTarget,
                item.TaskId, item.AgreementId, item.ApplicationId, item.ConversationId,
                item.ReportId, item.CreatedAt, item.ReadAt))
            .ToArrayAsync(cancellationToken);

        var unreadConversations = 0;
        if (!user.IsAdministrator)
        {
            var conversationIds = db.Conversations.Where(item => item.PosterId == user.Id || item.ApplicantId == user.Id)
                .Select(item => item.Id);
            unreadConversations = await db.ConversationMessages
                .Where(message => conversationIds.Contains(message.ConversationId) && message.SenderId != user.Id)
                .Where(message => !db.ConversationReads.Any(read => read.ConversationId == message.ConversationId
                    && read.UserId == user.Id && read.LastReadAt >= message.CreatedAt))
                .Select(message => message.ConversationId).Distinct().CountAsync(cancellationToken);
        }

        return Results.Ok(new NotificationSummaryResponse(unreadCount, unreadConversations, items));
    }

    private static async Task<IResult> MarkAllReadAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();
        var unread = await db.Notifications.Where(item => item.UserId == user.Id && item.ReadAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        foreach (var item in unread) item.ReadAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { markedRead = unread.Count });
    }

    private static async Task<IResult> MarkReadAsync(
        Guid notificationId, ClaimsPrincipal principal, TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null) return Results.Unauthorized();
        var item = await db.Notifications.SingleOrDefaultAsync(
            notification => notification.Id == notificationId && notification.UserId == user.Id,
            cancellationToken);
        if (item is null) return Results.NotFound();
        item.ReadAt ??= DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { item.Id, item.ReadAt, item.LocalTarget });
    }
}
