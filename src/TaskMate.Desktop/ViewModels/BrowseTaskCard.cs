using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using TaskMate.Contracts;

namespace TaskMate.Desktop.ViewModels;

public sealed partial class BrowseTaskCard(TaskSummaryResponse task) : ObservableObject
{
    public TaskSummaryResponse Task { get; } = task;
    public Guid Id => Task.Id;
    public string Title => Task.Title;
    public string BudgetLabel => Task.BudgetToBeDiscussed || Task.Budget is null
        ? "Budget to be discussed" : $"₱{Task.Budget:#,0.##}";
    public string ApplicationLabel => ApplicationStatus.Label(Application?.Status);
    public string ApplicationDescription => ApplicationStatus.Description(Application?.Status);

    [ObservableProperty, NotifyPropertyChangedFor(nameof(ApplicationLabel)), NotifyPropertyChangedFor(nameof(ApplicationDescription))]
    private TaskApplicationResponse? application;
}

public static class ApplicationStatus
{
    public static readonly FuncValueConverter<string?, string> LabelConverter = new(Label);
    public static readonly FuncValueConverter<string?, string> DescriptionConverter = new(Description);

    public static string Label(string? status) => status switch
    {
        "pending" => "Application submitted",
        "accepted" => "Accepted",
        "declined" => "Declined",
        "withdrawn" => "Withdrawn",
        "cancelled" => "Cancelled",
        _ => "Application on file",
    };

    public static string Description(string? status) => status switch
    {
        "pending" => "Waiting for the poster to review your application.",
        "accepted" => "The poster accepted your application.",
        "declined" => "The poster declined your application.",
        "withdrawn" => "You withdrew this application.",
        "cancelled" => "The agreement for this application was cancelled.",
        _ => string.Empty,
    };
}
