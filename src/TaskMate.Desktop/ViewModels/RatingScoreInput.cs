using CommunityToolkit.Mvvm.ComponentModel;

namespace TaskMate.Desktop.ViewModels;

public partial class RatingScoreInput(string key, string label) : ObservableObject
{
    public string Key { get; } = key;
    public string Label { get; } = label;

    [ObservableProperty] private int score = 5;
}
