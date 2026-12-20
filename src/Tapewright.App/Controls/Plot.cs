using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Tapewright.App.Controls;

/// <summary>Colours and lettering shared by the instruments.</summary>
internal static class Plot
{
    public static readonly IBrush Back = new SolidColorBrush(Color.Parse("#131417"));
    public static readonly IBrush Soft = new SolidColorBrush(Color.Parse("#A5A7AB"));
    public static readonly IBrush Text = new SolidColorBrush(Color.Parse("#F8F1E0"));
    public static readonly IBrush Good = new SolidColorBrush(Color.Parse("#7CCBA2"));
    public static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#FFD02E"));
    public static readonly IBrush Alarm = new SolidColorBrush(Color.Parse("#FF8075"));
    public static readonly IBrush Right = new SolidColorBrush(Color.Parse("#FF9A0A"));
    public static readonly Pen Grid = new(new SolidColorBrush(Colors.White, 0.09), 1);
    public static readonly Pen Axis = new(new SolidColorBrush(Colors.White, 0.22), 1);

    private static readonly Typeface Face = new("fonts:Inter#Inter");

    public static FormattedText Label(string text, IBrush brush, double size = 11) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, Face, size, brush);

    public static void Write(DrawingContext context, string text, Point at, IBrush? brush = null, double size = 11) =>
        context.DrawText(Label(text, brush ?? Soft, size), at);
}
