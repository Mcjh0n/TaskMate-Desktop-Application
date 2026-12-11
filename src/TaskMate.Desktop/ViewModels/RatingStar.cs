using CommunityToolkit.Mvvm.ComponentModel;

namespace TaskMate.Desktop.ViewModels;

public partial class RatingStar(int value) : ObservableObject
{
    public int Value { get; } = value;
    public string Label => Value == 1 ? "1 star" : $"{Value} stars";
    public string Glyph => IsFilled ? "★" : "☆";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Glyph))]
    private bool isFilled;
}
