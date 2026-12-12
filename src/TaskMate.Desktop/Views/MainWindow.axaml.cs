using Avalonia;
using Avalonia.Controls;

namespace TaskMate.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Title = $"TaskMate Desktop {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null || WindowState != WindowState.Normal)
            return;

        // Window dimensions are in logical units. The work area is in pixels and excludes the taskbar.
        var area = screen.WorkingArea;
        var scale = screen.Scaling;
        var frame = FrameSize ?? ClientSize;
        var borderWidth = Math.Max(0, frame.Width - ClientSize.Width);
        var borderHeight = Math.Max(0, frame.Height - ClientSize.Height);
        var width = Math.Min(Width, Math.Floor(area.Width / scale - borderWidth));
        var height = Math.Min(Height, Math.Floor(area.Height / scale - borderHeight));
        if (width <= 0 || height <= 0)
            return;

        MinWidth = Math.Min(MinWidth, width);
        MinHeight = Math.Min(MinHeight, height);
        Width = width;
        Height = height;

        var frameWidth = (int)Math.Ceiling((width + borderWidth) * scale);
        var frameHeight = (int)Math.Ceiling((height + borderHeight) * scale);
        Position = new PixelPoint(
            area.X + Math.Max(0, (area.Width - frameWidth) / 2),
            area.Y + Math.Max(0, (area.Height - frameHeight) / 2));
    }
}
