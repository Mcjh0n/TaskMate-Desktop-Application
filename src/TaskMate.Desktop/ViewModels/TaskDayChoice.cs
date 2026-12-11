using CommunityToolkit.Mvvm.ComponentModel;
using TaskMate.Contracts;

namespace TaskMate.Desktop.ViewModels;

public partial class TaskDayChoice(TaskMateOption option) : ObservableObject
{
    public string Key => option.Key;
    public string Label => option.Label;

    [ObservableProperty]
    private bool isSelected;
}
