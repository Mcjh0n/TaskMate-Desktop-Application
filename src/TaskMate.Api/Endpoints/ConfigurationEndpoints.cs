using Microsoft.Extensions.Options;
using TaskMate.Application.Configuration;
using TaskMate.Contracts;

namespace TaskMate.Api.Endpoints;

public static class ConfigurationEndpoints
{
    public static IEndpointRouteBuilder MapConfigurationEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/api/v1/configuration", (IOptions<TaskMateOptions> settings) =>
        {
            var options = settings.Value;
            return Results.Ok(new TaskMateConfigurationResponse(
                ToOptions(options.UserTypes),
                ToOptions(options.Categories),
                ToOptions(options.WorkModes),
                ToOptions(options.WorkTypes),
                ToOptions(options.PayTimings),
                ToOptions(options.DaysOfWeek),
                ToOptions(options.PaymentMethods),
                options.RequireInstitutionalEmail,
                options.StudentsCanPost,
                options.StudentVerification.UnverifiedStudentsCanBrowse,
                options.StudentVerification.AutoVerifyInstitutionalEmail,
                Math.Clamp(options.Notifications.PollSeconds, 5, 120),
                ToOptions(options.Ratings.Dimensions.GetValueOrDefault("poster_to_student", [])),
                ToOptions(options.Ratings.Dimensions.GetValueOrDefault("student_to_poster", [])),
                Math.Clamp(options.Ratings.WindowDays, 1, 365),
                options.Ratings.Visibility == "immediate" ? "immediate" : "after_both",
                Math.Clamp(options.Ratings.MinCountForAverage, 1, 50),
                options.Reports.Types.Select(pair => new TaskMateOption(pair.Key, pair.Value.Label)).ToArray(),
                ToOptions(options.Reports.Decisions),
                ToOptions(options.Reports.Outcomes),
                options.Reports.EvidenceExtensions,
                Math.Clamp(options.Reports.EvidenceMaxFiles, 1, 20),
                Math.Clamp(options.Reports.EvidenceMaxBytes, 1024, 50_000_000))
            {
                FacultyDepartments = ToOptions(options.FacultyDepartments),
                StudentPrograms = options.StudentPrograms.Select(program => new TaskMateOption(program, program)).ToArray(),
                InstitutionalEmailDomains = options.InstitutionalEmailDomains,
            });
        }).AllowAnonymous();

        return endpoints;
    }

    private static TaskMateOption[] ToOptions(IReadOnlyDictionary<string, string> values) =>
        values.Select(pair => new TaskMateOption(pair.Key, pair.Value)).ToArray();
}
