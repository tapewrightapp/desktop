using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Tapewright.App.Controls;

/// <summary>A tape's cover: the user's own picture, or one drawn from its title.</summary>
public sealed class Cover : Control
{
    public static readonly StyledProperty<string> TitleProperty =
        AvaloniaProperty.Register<Cover, string>(nameof(Title), string.Empty);

    public static readonly StyledProperty<int?> YearProperty = AvaloniaProperty.Register<Cover, int?>(nameof(Year));

    public static readonly StyledProperty<Bitmap?> PictureProperty =
        AvaloniaProperty.Register<Cover, Bitmap?>(nameof(Picture));

    // Paper, stripes and lettering, in the style of blank-tape boxes.
    private static readonly (string Paper, string[] Stripes, string Ink)[] Looks =
    [
        ("#F3E9D2", ["#D94F00", "#FF9A0A", "#FFD02E"], "#1A1714"),
        ("#15283B", ["#2E6F95", "#57B8C9", "#F3E9D2"], "#F3E9D2"),
        ("#5A1A1F", ["#A63A2B", "#F0703C", "#FFC46B"], "#FBEBD3"),
        ("#173A31", ["#2F7D5B", "#8CC084", "#F2E7B6"], "#F4EED8"),
        ("#2A1C3D", ["#6D4AA0", "#D46A9F", "#FFB27A"], "#F8EBDD"),
        ("#D9DEDA", ["#24527A", "#D8412F", "#E9A820"], "#16202A"),
    ];

    static Cover() => AffectsRender<Cover>(TitleProperty, YearProperty, PictureProperty);

    public string Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public int? Year
    {
        get => GetValue(YearProperty);
        set => SetValue(YearProperty, value);
    }

    public Bitmap? Picture
    {
        get => GetValue(PictureProperty);
        set => SetValue(PictureProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var box = new Rect(Bounds.Size);
        using (context.PushClip(new RoundedRect(box, box.Width * 0.035)))
        {
            if (Picture is { } picture)
            {
                // Fills the cover and trims whatever does not fit.
                double scale = Math.Max(box.Width / picture.Size.Width, box.Height / picture.Size.Height);
                context.DrawImage(picture, box.CenterRect(new Rect(picture.Size * scale)));
            }
            else
            {
                Draw(context, box);
            }
        }
    }

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));

    private void Draw(DrawingContext context, Rect box)
    {
        // The same title always gets the same look.
        int seed = Title.Aggregate(17, (sum, letter) => unchecked((sum * 31) + letter)) & int.MaxValue;
        (string paper, string[] stripes, string ink) = Looks[seed % Looks.Length];
        double w = box.Width, h = box.Height, thick = w * 0.085;
        context.FillRectangle(Brush(paper), box);

        // Three folded stripes, like the logo.
        bool rising = seed / 7 % 2 == 0;
        double fold = w * (0.34 + (seed / 13 % 4 * 0.1));
        double drop = h * 0.2;
        for (int i = 0; i < stripes.Length; i++)
        {
            double y = (h * 0.56) + (i * thick);
            double far = rising ? y - drop : y + drop;
            var stripe = new StreamGeometry();
            using (StreamGeometryContext path = stripe.Open())
            {
                path.BeginFigure(new Point(0, y), true);
                path.LineTo(new Point(fold, y));
                path.LineTo(new Point(w, far));
                path.LineTo(new Point(w, far + thick + 0.5));
                path.LineTo(new Point(fold, y + thick + 0.5));
                path.LineTo(new Point(0, y + thick + 0.5));
                path.EndFigure(true);
            }

            context.DrawGeometry(Brush(stripes[i]), null, stripe);
        }

        double margin = w * 0.09, room = w - (margin * 2);
        FormattedText title;
        double size = w * 0.15;
        do
        {
            title = Write(Title, size, FontWeight.Bold, ink);
            title.MaxTextWidth = room;
            size *= 0.92;
        }
        while (size > w * 0.05 && (title.Height > h * 0.31 || LongestWord(size / 0.92, ink) > room));

        context.DrawText(title, new Point(margin, margin));
        if (Year is { } year)
        {
            FormattedText text = Write(year.ToString(CultureInfo.InvariantCulture), w * 0.075, FontWeight.Medium, ink);
            context.DrawText(text, new Point(margin, h - margin - text.Height));
        }
    }

    private double LongestWord(double size, string ink) =>
        Title.Split(' ').Max(word => Write(word, size, FontWeight.Bold, ink).Width);

    private static FormattedText Write(string text, double size, FontWeight weight, string ink) => new(
        text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
        new Typeface("fonts:Inter#Inter", FontStyle.Normal, weight), size, Brush(ink))
    {
        LineHeight = size * 1.06,
    };
}
