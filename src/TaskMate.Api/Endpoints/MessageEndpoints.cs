using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Infrastructure.Persistence;
using TaskMate.Infrastructure.Tasks;

namespace TaskMate.Api.Endpoints;

public static class MessageEndpoints
{
    public static IEndpointRouteBuilder MapMessageEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var messages = endpoints.MapGroup("/api/v1/messages")
            .RequireAuthorization()
            .RequireRateLimiting("messages");
        messages.MapGet("", ListAsync);
        messages.MapGet("/{conversationId:guid}", ShowAsync);
        messages.MapGet("/{conversationId:guid}/updates", UpdatesAsync);
        messages.MapPost("/{conversationId:guid}/send", SendAsync);
        messages.MapPost("/{conversationId:guid}/close", CloseAsync);
        messages.MapPost("/{conversationId:guid}/reopen", ReopenAsync);
        return endpoints;
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var currentUserId = user!.Id;

        var conversations = await db.Conversations
            .Where(item => item.PosterId == currentUserId || item.ApplicantId == currentUserId)
            .OrderByDescending(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        var taskIds = conversations.Select(item => item.TaskId).Distinct().ToArray();
        var conversationIds = conversations.Select(item => item.Id).ToArray();
        var otherIds = conversations.Select(item => item.PosterId == currentUserId ? item.ApplicantId : item.PosterId).Distinct().ToArray();
        var titles = await db.Tasks.Where(item => taskIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Title, cancellationToken);
        var names = await db.Users.Where(item => otherIds.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, item => item.Name, cancellationToken);
        var lastMessages = await db.ConversationMessages.Where(item => conversationIds.Contains(item.ConversationId))
            .GroupBy(item => item.ConversationId)
            .Select(group => new { Id = group.Key, Last = group.Max(item => (DateTimeOffset?)item.CreatedAt) })
            .ToDictionaryAsync(item => item.Id, item => item.Last, cancellationToken);
        var unreadCounts = await db.ConversationMessages
            .Where(message => conversationIds.Contains(message.ConversationId) && message.SenderId != currentUserId)
            .Where(message => !db.ConversationReads.Any(read => read.ConversationId == message.ConversationId
                && read.UserId == currentUserId && read.LastReadAt >= message.CreatedAt))
            .GroupBy(message => message.ConversationId)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Id, item => item.Count, cancellationToken);

        return Results.Ok(conversations.Select(item =>
        {
            var otherId = item.PosterId == currentUserId ? item.ApplicantId : item.PosterId;
            return new ConversationSummaryResponse(
                item.Id, item.TaskId, item.ApplicationId,
                titles.GetValueOrDefault(item.TaskId, "Task"),
                names.GetValueOrDefault(otherId, "Participant"),
                item.ClosedAt is not null,
                item.CreatedAt,
                lastMessages.GetValueOrDefault(item.Id),
                unreadCounts.GetValueOrDefault(item.Id));
        }));
    }

    private static async Task<IResult> ShowAsync(
        Guid conversationId, ClaimsPrincipal principal, TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var conversation = await ParticipantConversationAsync(conversationId, user!.Id, db, cancellationToken);
        if (conversation is null) return Results.NotFound();
        var response = await ToResponseAsync(conversation, user.Id, db, cancellationToken);
        await MarkReadAsync(conversation.Id, user.Id, response.Messages.LastOrDefault()?.CreatedAt, db, cancellationToken);
        return Results.Ok(response);
    }

    private static async Task<IResult> UpdatesAsync(
        Guid conversationId, DateTimeOffset? after, ClaimsPrincipal principal,
        TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var conversation = await ParticipantConversationAsync(conversationId, user!.Id, db, cancellationToken);
        if (conversation is null) return Results.NotFound();
        var updates = await MessageQuery(conversationId, db, after).ToArrayAsync(cancellationToken);
        if (updates.Length > 0)
            await MarkReadAsync(conversationId, user.Id, updates[^1].CreatedAt, db, cancellationToken);
        return Results.Ok(updates);
    }

    private static async Task<IResult> SendAsync(
        Guid conversationId, ConversationMessageRequest request, ClaimsPrincipal principal,
        TaskMateDbContext db, IOptions<TaskMateOptions> settings, TaskMateNotifications notifications,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var conversation = await ParticipantConversationAsync(conversationId, user!.Id, db, cancellationToken);
        if (conversation is null) return Results.NotFound();
        if (conversation.ClosedAt is not null)
            return Results.Conflict(new { message = "This conversation is closed." });

        var maximum = Math.Clamp(settings.Value.Messages.MaxLength, 1, 5000);
        if (string.IsNullOrWhiteSpace(request.Body) || request.Body.Trim().Length > maximum)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["body"] = [$"Enter a message of no more than {maximum} characters."] });

        var message = new ConversationMessage
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            SenderId = user.Id,
            Body = request.Body.Trim(),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.ConversationMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        var recipientId = user.Id == conversation.PosterId ? conversation.ApplicantId : conversation.PosterId;
        await notifications.SendAsync(recipientId, "message.received", $"/messages/{conversation.Id}",
            taskId: conversation.TaskId, applicationId: conversation.ApplicationId,
            conversationId: conversation.Id, cancellationToken: cancellationToken);
        return Results.Created($"/api/v1/messages/{conversation.Id}",
            new ConversationMessageResponse(message.Id, user.Id, user.Name, message.Body, message.CreatedAt));
    }

    private static async Task<IResult> CloseAsync(
        Guid conversationId, ClaimsPrincipal principal, TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var conversation = await ParticipantConversationAsync(conversationId, user!.Id, db, cancellationToken);
        if (conversation is null) return Results.NotFound();
        if (conversation.ClosedAt is null)
        {
            conversation.ClosedAt = DateTimeOffset.UtcNow;
            conversation.ClosedBy = user.Id;
            db.ConversationEvents.Add(new ConversationEvent
            {
                Id = Guid.NewGuid(), ConversationId = conversation.Id, UserId = user.Id,
                Event = "closed", CreatedAt = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        return Results.Ok(new { conversation.Id, IsClosed = true });
    }

    private static async Task<IResult> ReopenAsync(
        Guid conversationId, ClaimsPrincipal principal, TaskMateDbContext db,
        CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (!CanUseMessages(user)) return Results.Forbid();
        var conversation = await ParticipantConversationAsync(conversationId, user!.Id, db, cancellationToken);
        if (conversation is null) return Results.NotFound();
        if (conversation.ClosedAt is null || conversation.ClosedBy != user.Id)
            return Results.Forbid();
        conversation.ClosedAt = null;
        conversation.ClosedBy = null;
        db.ConversationEvents.Add(new ConversationEvent
        {
            Id = Guid.NewGuid(), ConversationId = conversation.Id, UserId = user.Id,
            Event = "reopened", CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(new { conversation.Id, IsClosed = false });
    }

    private static async Task<Conversation?> ParticipantConversationAsync(
        Guid conversationId, Guid userId, TaskMateDbContext db, CancellationToken cancellationToken) =>
        await db.Conversations.SingleOrDefaultAsync(item => item.Id == conversationId
            && (item.PosterId == userId || item.ApplicantId == userId), cancellationToken);

    private static bool CanUseMessages(Infrastructure.Identity.TaskMateUser? user) =>
        user is not null && !user.IsAdministrator && user.VerificationStatus == VerificationStatus.Verified;

    private static async Task MarkReadAsync(
        Guid conversationId, Guid userId, DateTimeOffset? latestMessageAt,
        TaskMateDbContext db, CancellationToken cancellationToken)
    {
        if (latestMessageAt is null) return;
        var receipt = await db.ConversationReads.SingleOrDefaultAsync(
            item => item.ConversationId == conversationId && item.UserId == userId, cancellationToken);
        if (receipt is null)
        {
            db.ConversationReads.Add(new ConversationRead
            {
                ConversationId = conversationId,
                UserId = userId,
                LastReadAt = latestMessageAt.Value,
            });
        }
        else if (receipt.LastReadAt < latestMessageAt.Value)
        {
            receipt.LastReadAt = latestMessageAt.Value;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task<ConversationResponse> ToResponseAsync(
        Conversation conversation, Guid currentUserId, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var otherId = conversation.PosterId == currentUserId ? conversation.ApplicantId : conversation.PosterId;
        var taskTitle = await db.Tasks.Where(item => item.Id == conversation.TaskId)
            .Select(item => item.Title).SingleAsync(cancellationToken);
        var otherName = await db.Users.Where(item => item.Id == otherId)
            .Select(item => item.Name).SingleAsync(cancellationToken);
        var messages = await MessageQuery(conversation.Id, db).ToArrayAsync(cancellationToken);
        var summary = new ConversationSummaryResponse(
            conversation.Id, conversation.TaskId, conversation.ApplicationId, taskTitle,
            otherName, conversation.ClosedAt is not null, conversation.CreatedAt,
            messages.LastOrDefault()?.CreatedAt,
            0);
        return new ConversationResponse(summary, messages);
    }

    private static IQueryable<ConversationMessageResponse> MessageQuery(
        Guid conversationId, TaskMateDbContext db, DateTimeOffset? after = null)
    {
        var messages = db.ConversationMessages.Where(message => message.ConversationId == conversationId);
        if (after is { } timestamp)
        {
            var utcTimestamp = timestamp.ToUniversalTime();
            messages = messages.Where(message => message.CreatedAt > utcTimestamp);
        }

        return from message in messages
               join sender in db.Users on message.SenderId equals sender.Id
               orderby message.CreatedAt, message.Id
               select new ConversationMessageResponse(message.Id, sender.Id, sender.Name, message.Body, message.CreatedAt);
    }
}
