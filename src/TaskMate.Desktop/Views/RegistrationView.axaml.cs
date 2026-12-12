using System.ComponentModel;
using Avalonia.Controls;
using TaskMate.Desktop.ViewModels;

namespace TaskMate.Desktop.Views;

public partial class RegistrationView : UserControl
{
    private MainViewModel? model;

    public RegistrationView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (model is not null) model.PropertyChanged -= OnRegistrationChanged;
        model = DataContext as MainViewModel;
        if (model is not null) model.PropertyChanged += OnRegistrationChanged;
    }

    private void OnRegistrationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.RegistrationStep))
            RegistrationScroll.Offset = default;
    }
}
