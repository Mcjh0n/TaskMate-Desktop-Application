namespace TaskMate.Api.Services;

public sealed record TaskMateAlertCopy(string Title, string Body);

public static class TaskMateAlertCatalog
{
    private static readonly IReadOnlyDictionary<string, TaskMateAlertCopy> Copy =
        new Dictionary<string, TaskMateAlertCopy>(StringComparer.Ordinal)
        {
            ["application.received"] = new("New application", "A student applied to one of your tasks."),
            ["application.accepted"] = new("Application accepted", "Your application was accepted. Review the agreement terms."),
            ["application.declined"] = new("Application update", "There is an update to one of your applications."),
            ["task.reviewed"] = new("Task review update", "An administrator reviewed one of your tasks."),
            ["agreement.updated"] = new("Agreement update", "There is an update to an agreement you are part of."),
            ["completion.updated"] = new("Completion update", "There is an update to the task completion status."),
            ["payment.updated"] = new("Payment status update", "There is an update to the payment status."),
            ["message.received"] = new("New message", "You have a new private message in TaskMate."),
            ["report.filed"] = new("Report submitted", "Your report was submitted for administrator review."),
            ["report.reply"] = new("Report response", "There is a new response to a report you are part of."),
            ["rating.visible"] = new("Rating update", "A rating is now available to view."),
        };

    public static bool TryGet(string eventName, out TaskMateAlertCopy copy) => Copy.TryGetValue(eventName, out copy!);
}
