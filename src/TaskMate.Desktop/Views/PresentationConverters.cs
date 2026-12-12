using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Layout;

namespace TaskMate.Desktop.Views;

public static class PresentationConverters
{
    public static readonly IValueConverter StatusLabel = new FuncValueConverter<string, string>(value =>
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var label = value.Replace('_', ' ');
        return char.ToUpper(label[0], CultureInfo.CurrentCulture) + label[1..];
    });

    public static readonly IValueConverter LocalTimestamp = new FuncValueConverter<DateTimeOffset, string>(
        value => value.ToLocalTime().ToString("MMM d, yyyy · h:mm tt", CultureInfo.CurrentCulture));

    public static readonly IValueConverter PositiveCount = new FuncValueConverter<int, bool>(value => value > 0);

    public static readonly IMultiValueConverter MessageAlignment =
        new FuncMultiValueConverter<object, HorizontalAlignment>(values =>
            values is [Guid senderId, Guid userId] && senderId == userId ? HorizontalAlignment.Right : HorizontalAlignment.Left);
}
