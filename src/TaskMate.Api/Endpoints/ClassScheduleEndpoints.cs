using System.Security.Claims;
using Microsoft.Extensions.Options;
using TaskMate.Api.Services;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;
using TaskMate.Domain.Access;
using TaskMate.Domain.Scheduling;
using TaskMate.Infrastructure.Persistence;

namespace TaskMate.Api.Endpoints;

public static class ClassScheduleEndpoints
{
    public static IEndpointRouteBuilder MapClassScheduleEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/me/class-schedule", GetAsync).RequireAuthorization();
        endpoints.MapPut("/api/v1/me/class-schedule", SaveAsync).RequireAuthorization();
        return endpoints;
    }

    private static async Task<IResult> GetAsync(
        ClaimsPrincipal principal, TaskMateDbContext db, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || user.AccountType != AccountType.Student || user.IsAdministrator)
            return Results.Forbid();

        return Results.Ok(user.GetClassSchedule().Select(item =>
            new ClassScheduleResponse(item.Day, item.StartTime, item.EndTime, item.Label)));
    }

    private static async Task<IResult> SaveAsync(
        SaveClassScheduleRequest request, ClaimsPrincipal principal, TaskMateDbContext db,
        IOptions<TaskMateOptions> settings, CancellationToken cancellationToken)
    {
        var user = await TaskApiHelpers.CurrentUserAsync(principal, db, cancellationToken);
        if (user is null || user.AccountType != AccountType.Student || user.IsAdministrator)
            return Results.Forbid();
        if (request.Blocks is null || request.Blocks.Length > Math.Clamp(settings.Value.ClassSchedule.MaxBlocks, 1, 100))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["blocks"] = [$"You can save up to {settings.Value.ClassSchedule.MaxBlocks} class blocks."],
            });

        var blocks = new List<ClassScheduleBlock>();
        foreach (var item in request.Blocks)
        {
            if (!settings.Value.DaysOfWeek.ContainsKey(item.Day)
                || item.EndTime <= item.StartTime
                || item.Label?.Length > 100)
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["blocks"] = ["Enter a valid day, label, and time range for each class block."],
                });
            blocks.Add(new ClassScheduleBlock(item.Day, item.StartTime, item.EndTime, item.Label?.Trim()));
        }

        user.ReplaceClassSchedule(blocks);
        await db.SaveChangesAsync(cancellationToken);
        return Results.Ok(blocks.Select(item =>
            new ClassScheduleResponse(item.Day, item.StartTime, item.EndTime, item.Label)));
    }
}
