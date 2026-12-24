using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PaperlessScan.Christmas;

/// <summary>Vector drawings. Figures stand on y = 0, so negative values point up.</summary>
internal static class ChristmasArt
{
    public static readonly Brush[] Colors = [Solid("#E5484D"), Solid("#F5B82E"), Solid("#3E8EDE"), Solid("#38A169")];
    public static readonly Brush Snow = Solid("#FFFFFF");
    public static readonly Brush SnowShade = Solid("#DCE9F3");
    public static readonly Pen SnowEdge = Line("#A9C3D6", 1.3);

    /// <summary>Lights and flakes appear in large numbers, so they are ready-made pictures for each color and brightness.</summary>
    public const int LightSteps = 12;
    public const double LightGlow = 3.4;
    public static readonly ImageSource[][] Lights = [.. Colors.Select(brush =>
        Enumerable.Range(0, LightSteps).Select(step => Light(((SolidColorBrush)brush).Color, step / (LightSteps - 1.0))).ToArray())];
    public static readonly ImageSource Flake = Bitmap(16, 16, draw => draw.DrawEllipse(Snow, null, new Point(8, 8), 7.5, 7.5));

    private static readonly Brush Red = Solid("#D0343C");
    private static readonly Brush DarkRed = Solid("#A8242D");
    private static readonly Brush Gold = Solid("#F2B632");
    private static readonly Brush Brown = Solid("#8A5A35");
    private static readonly Brush DarkBrown = Solid("#6B4325");
    private static readonly Brush Skin = Solid("#F6CFAE");
    private static readonly Brush Black = Solid("#25313B");

    public static readonly Drawing Hat = Draw(draw =>
    {
        draw.DrawGeometry(Red, null, Shape("M 11,58 C 14,26 34,3 58,7 C 80,11 94,26 98,46 C 88,36 80,33 73,35 C 76,43 78,50 79,58 Z"));
        draw.DrawGeometry(DarkRed, null, Shape("M 73,35 C 67,27 58,23 49,24 C 60,30 66,44 67,58 L 79,58 C 78,50 76,43 73,35 Z"));
        draw.DrawRoundedRectangle(Snow, SnowEdge, new Rect(4, 54, 82, 17), 8.5, 8.5);
        draw.DrawEllipse(Snow, SnowEdge, new Point(97, 47), 9, 9);
    });

    public static readonly Drawing Tree = Draw(draw =>
    {
        draw.DrawRectangle(DarkBrown, null, new Rect(-7, -20, 14, 22));
        draw.DrawGeometry(Solid("#1D6249"), null, Shape("M -54,-16 Q 0,0 54,-16 L 0,-94 Z"));
        draw.DrawGeometry(Solid("#247A5A"), null, Shape("M -43,-57 Q 0,-43 43,-57 L 0,-124 Z"));
        draw.DrawGeometry(Solid("#2E936C"), null, Shape("M -31,-95 Q 0,-83 31,-95 L 0,-152 Z"));
        draw.DrawGeometry(Snow, null, Shape("M 0,-152 L 13,-128 Q 9,-124 5,-129 Q 1,-122 -4,-129 Q -9,-124 -13,-128 Z"));
        draw.DrawGeometry(Snow, null, Shape("M -31,-95 L -21,-113 Q -17,-106 -20,-101 Q -25,-94 -31,-95 Z"));
        draw.DrawGeometry(Snow, null, Shape("M 43,-57 L 31,-76 Q 26,-68 30,-63 Q 35,-56 43,-57 Z"));
        draw.DrawGeometry(Snow, null, Shape("M -54,-16 L -42,-33 Q -36,-25 -41,-19 Q -47,-14 -54,-16 Z"));
        draw.DrawGeometry(Gold, null, Shape(Star(0, -156, 11, 4.6)));
    });

    /// <summary>Position and color of each light on a tree.</summary>
    public static readonly (double X, double Y, int Color)[] TreeLights =
    [
        (0, -106, 0), (14, -99, 1), (-13, -92, 2), (-24, -66, 1), (-7, -61, 3), (10, -64, 0), (25, -68, 2),
        (3, -80, 1), (-35, -26, 0), (-18, -18, 2), (0, -21, 1), (18, -17, 3), (36, -25, 0), (-12, -38, 3), (13, -42, 2),
    ];

    public static readonly Drawing Snowman = Draw(draw =>
    {
        var arm = Line("#6B4325", 3);
        draw.DrawGeometry(null, arm, Shape("M -18,-76 L -44,-92 M -37,-88 L -40,-100 M -37,-88 L -48,-86"));
        draw.DrawGeometry(null, arm, Shape("M 18,-76 L 43,-88 M 36,-85 L 41,-96 M 36,-85 L 46,-80"));
        foreach (var (y, radius) in new[] { (-27.0, 30.0), (-70.0, 22.0), (-102.0, 16.0) })
        {
            draw.DrawEllipse(Snow, SnowEdge, new Point(0, y), radius, radius);
            draw.PushClip(Frozen(new EllipseGeometry(new Point(0, y), radius - 0.7, radius - 0.7)));
            draw.DrawGeometry(SnowShade, null, Frozen(new CombinedGeometry(GeometryCombineMode.Exclude,
                new EllipseGeometry(new Point(0, y), radius, radius),
                new EllipseGeometry(new Point(-radius * 0.22, y - radius * 0.2), radius * 0.98, radius * 0.98))));
            draw.Pop();
        }
        foreach (double y in new[] { -78.0, -67.0, -40.0, -28.0 })
            draw.DrawEllipse(Black, null, new Point(-2, y), 2.4, 2.4);
        draw.DrawGeometry(Red, null, Shape("M -16,-91 Q 0,-82 16,-91 L 17,-85 Q 0,-75 -17,-85 Z M 6,-84 L 15,-83 L 17,-60 L 9,-59 Z"));
        draw.DrawEllipse(Black, null, new Point(-8, -106), 2.2, 2.6);
        draw.DrawEllipse(Black, null, new Point(4, -106), 2.2, 2.6);
        draw.DrawGeometry(Solid("#F08A24"), null, Shape("M -2,-103 L -21,-98 L -2,-98.5 Z"));
        draw.DrawGeometry(null, Line("#25313B", 1.6), Shape("M -9,-95 Q -1,-90 6,-96"));
    });

    public static readonly Drawing TopHat = Draw(draw =>
    {
        draw.DrawRoundedRectangle(Black, null, new Rect(-12, -24, 24, 24), 2.5, 2.5);
        draw.DrawRectangle(Red, null, new Rect(-12, -9, 24, 5));
        draw.DrawRoundedRectangle(Black, null, new Rect(-20, -4, 40, 5), 2.5, 2.5);
    });

    public static readonly Drawing Sleigh = Draw(draw =>
    {
        // Sack and presents behind Santa
        draw.DrawRectangle(Solid("#3E8EDE"), null, new Rect(9, -66, 13, 14));
        draw.DrawRectangle(Gold, null, new Rect(14, -66, 3, 14));
        draw.DrawEllipse(Brown, null, new Point(20, -46), 17, 17);
        draw.DrawGeometry(DarkBrown, null, Shape("M 13,-61 Q 20,-66 27,-61 L 25,-57 L 15,-57 Z"));

        // Santa
        draw.DrawEllipse(Red, null, new Point(49, -40), 16, 19);
        draw.DrawRectangle(Black, null, new Rect(34, -39, 30, 4));
        draw.DrawRectangle(Gold, null, new Rect(47, -40, 6, 6));
        draw.DrawGeometry(null, Line("#B42B33", 7), Shape("M 50,-50 L 68,-45"));
        draw.DrawEllipse(Black, null, new Point(71, -44), 4, 4);
        draw.DrawEllipse(Skin, null, new Point(53, -65), 9, 9);
        draw.DrawGeometry(Snow, null, Shape("M 44,-65 Q 47,-60 53,-61 Q 61,-61 62,-64 Q 64,-50 54,-47 Q 43,-49 44,-65 Z"));
        draw.DrawEllipse(Solid("#E9A48A"), null, new Point(62, -65), 2.4, 2.4);
        draw.DrawEllipse(Black, null, new Point(57, -68), 1.3, 1.5);
        draw.DrawGeometry(Red, null, Shape("M 43,-70 C 44,-82 53,-87 61,-72 Z M 45,-76 C 40,-86 34,-82 32,-76 C 38,-80 42,-76 46,-70 Z"));
        draw.DrawRoundedRectangle(Snow, null, new Rect(42, -74, 21, 5), 2.5, 2.5);
        draw.DrawEllipse(Snow, null, new Point(32, -75), 3.6, 3.6);

        // Sleigh
        draw.DrawGeometry(null, Line("#C98F1B", 3), Shape("M 20,-13 L 17,-3 M 60,-13 L 63,-3 M 2,-3 L 78,-3 C 92,-3 95,-15 86,-20"));
        draw.DrawGeometry(Red, null, Shape("M 1,-46 C -5,-28 2,-12 18,-12 L 66,-12 C 80,-12 88,-25 85,-42 C 78,-31 70,-29 60,-29 C 40,-29 28,-33 22,-47 C 18,-57 5,-57 1,-46 Z"));
        draw.DrawGeometry(null, Line("#F2B632", 2.4), Shape("M 22,-47 C 28,-33 40,-29 60,-29 C 70,-29 78,-31 85,-42"));
        draw.DrawGeometry(null, Line("#6B4325", 1.6), Shape("M 72,-43 Q 110,-32 142,-42 M 142,-42 Q 170,-36 194,-42"));
    });

    public static readonly Drawing Reindeer = Draw(draw =>
    {
        draw.DrawEllipse(Brown, null, new Point(0, -31), 18, 9.5);
        draw.DrawGeometry(Brown, null, Shape("M 8,-35 L 20,-55 L 29,-51 L 17,-28 Z"));
        draw.DrawGeometry(Brown, null, Shape("M 17,-59 C 23,-63 31,-59 38,-52 C 38,-47 30,-47 23,-49 C 17,-51 14,-56 17,-59 Z"));
        draw.DrawGeometry(null, Line("#5A3820", 2), Shape("M 20,-59 C 16,-66 17,-71 13,-76 M 17,-68 L 10,-69 M 23,-60 C 23,-68 26,-71 25,-78 M 24,-70 L 30,-74"));
        draw.DrawEllipse(Snow, null, new Point(-18, -35), 4, 3.4);
        draw.DrawEllipse(Black, null, new Point(27, -56), 1.3, 1.6);
        draw.DrawGeometry(Red, null, Shape("M 11,-41 L 23,-34 L 21,-30 L 9,-37 Z"));
    });

    public static readonly Pen ReindeerLeg = Line("#6B4325", 3.4);

    public static readonly Drawing[] Gifts = [Gift("#3E8EDE", "#F5B82E"), Gift("#D0343C", "#FFFFFF"), Gift("#38A169", "#D0343C")];

    private static Drawing Gift(string paper, string ribbon) => Draw(draw =>
    {
        draw.DrawRoundedRectangle(Solid(paper), null, new Rect(-10, -17, 20, 17), 1.5, 1.5);
        draw.DrawRectangle(Solid(ribbon), null, new Rect(-2, -17, 4, 17));
        draw.DrawRectangle(Solid(ribbon), null, new Rect(-10, -11, 20, 3.4));
        draw.DrawGeometry(null, Line(ribbon, 2.2), Shape("M 0,-17 C -10,-28 -12,-17 0,-17 C 10,-28 12,-17 0,-17"));
    });

    /// <summary>Turns a detailed drawing into a bitmap for the given scale, which is quicker to draw every frame.</summary>
    public static Drawing Picture(Drawing drawing, double scale)
    {
        var area = Rect.Inflate(drawing.Bounds, 2, 2);
        int width = (int)Math.Ceiling(area.Width * scale), height = (int)Math.Ceiling(area.Height * scale);
        var bitmap = Bitmap(width, height, context =>
        {
            context.PushTransform(new ScaleTransform(scale, scale));
            context.PushTransform(new TranslateTransform(-area.X, -area.Y));
            context.DrawDrawing(drawing);
        });
        return Frozen(new ImageDrawing(bitmap, new Rect(area.X, area.Y, width / scale, height / scale)));
    }

    private static ImageSource Light(Color color, double brightness) => Bitmap(48, 48, draw =>
    {
        var center = new Point(24, 24);
        const double radius = 24 / LightGlow;
        draw.DrawEllipse(new RadialGradientBrush(Color.FromArgb((byte)(170 * (0.25 + 0.75 * brightness)), color.R, color.G, color.B),
            Color.FromArgb(0, color.R, color.G, color.B)), null, center, 24, 24);
        draw.DrawEllipse(new SolidColorBrush(color), null, center, radius, radius);
        draw.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(190 * brightness), 255, 255, 255)), null, center, radius * 0.6, radius * 0.6);
    });

    private static BitmapSource Bitmap(int width, int height, Action<DrawingContext> paint)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            paint(context);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        return Frozen(bitmap);
    }

    public static string Star(double x, double y, double outer, double inner)
    {
        var points = Enumerable.Range(0, 10).Select(i =>
        {
            double radius = i % 2 == 0 ? outer : inner;
            double angle = -Math.PI / 2 + i * Math.PI / 5;
            return FormattableString.Invariant($"{x + radius * Math.Cos(angle):0.##},{y + radius * Math.Sin(angle):0.##}");
        });
        return "M " + string.Join(" L ", points) + " Z";
    }

    public static Geometry Shape(string data) => Frozen(Geometry.Parse(data));

    public static Brush Solid(string color) => Frozen(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)));

    public static Pen Line(string color, double width) => Frozen(new Pen(Solid(color), width)
    {
        StartLineCap = PenLineCap.Round,
        EndLineCap = PenLineCap.Round,
        LineJoin = PenLineJoin.Round,
    });

    public static T Frozen<T>(T item) where T : Freezable
    {
        item.Freeze();
        return item;
    }

    private static Drawing Draw(Action<DrawingContext> paint)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
            paint(context);
        return Frozen(drawing);
    }
}

/// <summary>A Santa hat to place on top of another element.</summary>
internal sealed class ChristmasHat : FrameworkElement
{
    public ChristmasHat() => IsHitTestVisible = false;

    protected override void OnRender(DrawingContext context)
    {
        double scale = ActualWidth / 108;
        context.PushTransform(new ScaleTransform(scale, scale));
        context.DrawDrawing(ChristmasArt.Hat);
        context.Pop();
    }
}
