using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static PaperlessScan.UiText;

namespace PaperlessScan.Christmas;

/// <summary>
/// Draws the scene behind the controls of its parent panel and reacts to the mouse there.
/// It must never disturb scanning, so any failure hides it for the rest of the session.
/// </summary>
internal sealed class ChristmasScene : FrameworkElement
{
    private static readonly Brush Sky = ChristmasArt.Frozen(new LinearGradientBrush(
        Color.FromRgb(0xBF, 0xD9, 0xEC), Color.FromRgb(0xE6, 0xF1, 0xF8), 90));
    private static readonly Brush Light = ChristmasArt.Frozen(new RadialGradientBrush(
        Color.FromArgb(215, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)));
    private static readonly Brush FarHill = ChristmasArt.Solid("#D3E4F0");
    private static readonly Brush NearHill = ChristmasArt.Solid("#E9F2F8");
    private static readonly Pen Cord = ChristmasArt.Line("#41655A", 1.6);
    private static readonly Pen BubbleEdge = ChristmasArt.Line("#C5D5E0", 1);
    private static readonly Brush Ink = ChristmasArt.Solid("#172D2A");
    private static readonly Geometry SparkShape = ChristmasArt.Shape("M 0,-1 Q 0.16,-0.16 1,0 Q 0.16,0.16 0,1 Q -0.16,0.16 -1,0 Q -0.16,-0.16 0,-1 Z");
    private static readonly Typeface Font = new("Segoe UI Semibold");

    private readonly ChristmasWorld world = new(new Random());
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private readonly Stopwatch clock = new();
    private readonly DrawingVisual background = new();
    private readonly DrawingVisual foreground = new();
    private Geometry corners = Geometry.Empty;
    private Drawing[] treePictures = [];
    private Drawing? snowmanPicture, sleighPicture, reindeerPicture;
    private Panel? host;
    private Point lastMouse;
    private object? hoveredButton;
    private double ledgeAge = 10, averageInterval, quietTime;
    private double playInterval = 30;
    private bool failed;

    public ChristmasScene()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        AddVisualChild(background);
        AddVisualChild(foreground);
        timer.Tick += (_, _) => Guard(Tick);
        Loaded += (_, _) => Guard(Attach);
        Unloaded += (_, _) => timer.Stop();
        IsVisibleChanged += (_, _) => Guard(UpdateTimer);
        SizeChanged += (_, _) => Guard(ArrangeScene);
    }

    /// <summary>Call this when a document has arrived in Paperless.</summary>
    public void Celebrate()
    {
        if (timer.IsEnabled)
        {
            quietTime = 0;
            Guard(world.Celebrate);
        }
    }

    protected override int VisualChildrenCount => 2;

    protected override Visual GetVisualChild(int index) => index == 0 ? background : foreground;

    private void Guard(Action action)
    {
        if (failed)
            return;
        try
        {
            action();
        }
        catch (Exception)
        {
            failed = true;
            timer.Stop();
            Dispatcher.BeginInvoke(() => Visibility = Visibility.Collapsed);
        }
    }

    private void Attach()
    {
        if (host is null && Parent is Panel panel)
        {
            host = panel;
            panel.PreviewMouseMove += (_, args) => Guard(() => MouseMoved(args));
            panel.PreviewMouseLeftButtonDown += (_, args) => Guard(() => MousePressed(args));
            panel.PreviewMouseLeftButtonUp += (_, _) => Guard(LetGo);
            panel.LostMouseCapture += (_, args) =>
            {
                if (args.OriginalSource == panel)
                    Guard(world.Release);
            };
            panel.MouseLeave += (_, _) => Guard(() =>
            {
                if (world.Held is null)
                    world.LeaveMouse();
                hoveredButton = null;
            });
            if (Window.GetWindow(this) is { } window)
            {
                var position = new Point(window.Left, window.Top);
                window.StateChanged += (_, _) => Guard(UpdateTimer);
                window.LocationChanged += (_, _) =>
                {
                    var moved = new Point(window.Left, window.Top) - position;
                    position += moved;
                    if (!timer.IsEnabled || window.WindowState != WindowState.Normal)
                        return;
                    quietTime = 0;
                    Guard(() => world.Whirl(moved.X, moved.Y));
                };
            }
        }
        UpdateTimer();
    }

    private void UpdateTimer()
    {
        bool run = IsVisible && SystemParameters.ClientAreaAnimation && Window.GetWindow(this)?.WindowState != WindowState.Minimized;
        if (run == timer.IsEnabled)
            return;
        if (run)
        {
            // Without graphics acceleration, draw less often to keep the processor free.
            playInterval = RenderCapability.Tier >> 16 == 0 ? 60 : 30;
            quietTime = 0;
            SetInterval(playInterval);
            clock.Restart();
            timer.Start();
        }
        else
        {
            timer.Stop();
        }
    }

    private void SetInterval(double milliseconds)
    {
        timer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        averageInterval = milliseconds;
    }

    private void MouseMoved(MouseEventArgs args)
    {
        if (!timer.IsEnabled)
            return;
        var point = args.GetPosition(this);
        // WPF also reports a move when only the content under a resting mouse changes.
        if (point != lastMouse)
            quietTime = 0;
        lastMouse = point;
        world.MoveMouse(point.X, point.Y);
        if (world.Held is not null)
            return;
        var button = FindControl(args.OriginalSource);
        if (button is not null && button != hoveredButton)
            world.HoverButton(button);
        hoveredButton = button;
    }

    private void MousePressed(MouseButtonEventArgs args)
    {
        if (!timer.IsEnabled)
            return;
        var control = FindControl(args.OriginalSource);
        if (control is not null)
        {
            world.ClickButton(control);
            return;
        }
        var point = args.GetPosition(this);
        world.Press(point.X, point.Y);
        args.Handled = true;
        if (world.Held is not null && host?.CaptureMouse() != true)
            world.Release();
    }

    private void LetGo()
    {
        if (world.Held is null)
            return;
        world.Release();
        if (host?.IsMouseCaptured == true)
            host.ReleaseMouseCapture();
    }

    /// <summary>Finds the control under the mouse, so the scene leaves its clicks alone.</summary>
    private static Control? FindControl(object? source)
    {
        Control? found = null;
        for (var item = source as DependencyObject; item is not null;
             item = (item is Visual ? VisualTreeHelper.GetParent(item) : null) ?? LogicalTreeHelper.GetParent(item))
        {
            if (item is ButtonBase or ComboBox or ComboBoxItem or RangeBase)
                found = (Control)item;
        }
        return found;
    }

    private void Tick()
    {
        double seconds = clock.Elapsed.TotalSeconds;
        clock.Restart();
        averageInterval += (Math.Min(seconds * 1000, 300) - averageInterval) * 0.04;
        if (averageInterval > timer.Interval.TotalMilliseconds * 1.9 && playInterval < 100)
            playInterval *= 1.4; // This PC cannot keep up, so draw less often.
        quietTime += seconds;
        double interval = quietTime > 6 ? Math.Max(60, playInterval) : playInterval;
        if (interval != timer.Interval.TotalMilliseconds)
            SetInterval(interval);
        ledgeAge += seconds;
        if (ledgeAge > 0.4)
        {
            ledgeAge = 0;
            UpdateLedges();
        }
        world.Step(seconds);
        Paint();
    }

    private void UpdateLedges()
    {
        var ledges = new List<(object, double, double, double, double)>();
        if (host is not null)
            Collect(host);
        world.SetLedges(ledges);

        void Collect(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ButtonBase or ComboBox)
                {
                    var control = (Control)child;
                    if (!control.IsVisible || control.ActualWidth < 60)
                        continue;
                    var area = control.TransformToVisual(this).TransformBounds(new Rect(control.RenderSize));
                    ledges.Add((control, area.Left, area.Top, area.Right, area.Bottom));
                }
                else if (child is not ScrollBar && child != this)
                {
                    Collect(child);
                }
            }
        }
    }

    private void ArrangeScene()
    {
        double width = ActualWidth, height = ActualHeight;
        world.Resize(width, height);
        if (world.Width != width)
            return;
        // Covering the corners is much cheaper than clipping every frame to a rounded shape.
        corners = ChristmasArt.Frozen(new CombinedGeometry(GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(-1, -1, width + 2, height + 2)),
            new RectangleGeometry(new Rect(0, 0, width, height), 13, 13)).GetFlattenedPathGeometry());

        var landscape = new DrawingVisual();
        using (var draw = landscape.RenderOpen())
        {
            draw.DrawRectangle(Sky, null, new Rect(0, 0, width, height));
            draw.DrawGeometry(FarHill, null, Hill(width, height, height * 0.24, 34, 260, 0.4));
            draw.DrawGeometry(NearHill, null, Hill(width, height, height * 0.14, 20, 190, 2.4));
            draw.DrawEllipse(Light, null, new Point(width / 2, height * 0.45), Math.Min(430, width * 0.5), height * 0.55);
        }
        // Large gradients are slow to redraw, so keep them as a picture.
        var dpi = VisualTreeHelper.GetDpi(this);
        var picture = new RenderTargetBitmap((int)Math.Ceiling(width * dpi.DpiScaleX), (int)Math.Ceiling(height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        picture.Render(landscape);
        using (var draw = background.RenderOpen())
            draw.DrawImage(ChristmasArt.Frozen(picture), new Rect(0, 0, picture.Width, picture.Height));
        treePictures = [.. world.Trees.Select(tree => ChristmasArt.Picture(ChristmasArt.Tree, world.Scale * tree.Scale * dpi.DpiScaleX))];
        snowmanPicture = ChristmasArt.Picture(ChristmasArt.Snowman, world.Scale * dpi.DpiScaleX);
        sleighPicture ??= ChristmasArt.Picture(ChristmasArt.Sleigh, dpi.DpiScaleX);
        reindeerPicture ??= ChristmasArt.Picture(ChristmasArt.Reindeer, dpi.DpiScaleX);
        Paint();
    }

    private static Geometry Hill(double width, double height, double level, double wave, double length, double shift)
    {
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new Point(0, height), true, true);
            for (double x = 0; x <= width + 12; x += 12)
                path.LineTo(new Point(x, height - level - wave * Math.Sin(x / length + shift)), false, false);
            path.LineTo(new Point(width + 12, height), false, false);
        }
        return ChristmasArt.Frozen(shape);
    }

    private void Paint()
    {
        if (world.Width == 0)
            return;
        using var draw = foreground.RenderOpen();
        DrawGarland(draw);
        if (world.SleighVisible)
            DrawSleigh(draw);
        for (int i = 0; i < world.Trees.Count; i++)
            DrawTree(draw, world.Trees[i], treePictures[i]);
        DrawSnowman(draw);
        DrawGround(draw);
        foreach (var gift in world.Gifts)
            At(draw, gift.X, gift.Y, 1, 0, () => draw.DrawDrawing(ChristmasArt.Gifts[gift.Color]));
        if (world.HatOff)
            At(draw, world.HatX, world.HatY, world.Scale, world.HatTurn, () => draw.DrawDrawing(ChristmasArt.TopHat));
        foreach (var ledge in world.Ledges)
            DrawLedge(draw, ledge);
        foreach (var flake in world.Flakes)
            draw.DrawImage(ChristmasArt.Flake, new Rect(flake.X - flake.Radius, flake.Y - flake.Radius, flake.Radius * 2, flake.Radius * 2));
        foreach (var ball in world.Balls)
            DrawBall(draw, ball);
        foreach (var particle in world.Particles)
            DrawParticle(draw, particle);
        draw.DrawGeometry(Window.GetWindow(this)?.Background, null, corners);
        DrawBubbles(draw);
    }

    private static void At(DrawingContext draw, double x, double y, double scale, double turn, Action paint)
    {
        draw.PushTransform(new MatrixTransform(Placed(x, y, scale, scale, turn)));
        paint();
        draw.Pop();
    }

    private static Matrix Placed(double x, double y, double scaleX, double scaleY, double turn)
    {
        var matrix = Matrix.Identity;
        matrix.Scale(scaleX, scaleY);
        matrix.Rotate(turn);
        matrix.Translate(x, y);
        return matrix;
    }

    /// <summary>Slowly fades each light up and down.</summary>
    private double Brightness(int light, bool excited) =>
        0.5 + 0.5 * Math.Sin(world.Time * (excited ? 9 : 2.4) + light * 1.9);

    private static void DrawLight(DrawingContext draw, double x, double y, double size, int color, double brightness)
    {
        int step = (int)Math.Round(brightness * (ChristmasArt.LightSteps - 1));
        double radius = size * ChristmasArt.LightGlow;
        draw.DrawImage(ChristmasArt.Lights[color][step], new Rect(x - radius, y - radius, radius * 2, radius * 2));
    }

    private void DrawGarland(DrawingContext draw)
    {
        int arcs = Math.Max(4, (int)(world.Width / 165));
        double span = world.Width / arcs;
        for (int arc = 0; arc < arcs; arc++)
        {
            double sway = Math.Sin(world.Time * 0.8 + arc) * 2;
            var cord = new StreamGeometry();
            using (var path = cord.Open())
            {
                path.BeginFigure(new Point(arc * span, -2), false, false);
                path.QuadraticBezierTo(new Point((arc + 0.5) * span + sway, 46), new Point((arc + 1) * span, -2), true, false);
            }
            draw.DrawGeometry(null, Cord, ChristmasArt.Frozen(cord));
            for (int i = 0; i < 5; i++)
            {
                double along = (i + 0.5) / 5, back = 1 - along;
                double x = back * back * arc * span + 2 * back * along * ((arc + 0.5) * span + sway) + along * along * (arc + 1) * span;
                double y = -2 * back * back + 2 * back * along * 46 - 2 * along * along + 5;
                int light = arc * 5 + i;
                DrawLight(draw, x, y, 4, light % 4, Brightness(light, hoveredButton is not null));
            }
        }
    }

    private void DrawTree(DrawingContext draw, Tree tree, Drawing picture)
    {
        double lean = tree.Shake > 0 ? Math.Sin(tree.Shake * 26) * tree.Shake * 3 : 0;
        At(draw, tree.X, world.TreeFoot(tree), world.Scale * tree.Scale, lean, () =>
        {
            draw.DrawDrawing(picture);
            int offset = (int)(tree.Position * 100);
            for (int i = 0; i < ChristmasArt.TreeLights.Length; i++)
            {
                var (x, y, color) = ChristmasArt.TreeLights[i];
                DrawLight(draw, x, y, 3.2, color, Brightness(i + offset, tree.Shake > 0));
            }
        });
    }

    private void DrawSnowman(DrawingContext draw)
    {
        double x = world.SnowmanX, foot = world.SnowmanFoot;
        if (world.SnowmanDown > 0)
        {
            draw.DrawEllipse(ChristmasArt.Snow, ChristmasArt.SnowEdge, new Point(x, foot - 4), 38 * world.Scale, 17 * world.Scale);
            return;
        }
        double growth = world.SnowmanGrowth;
        double wobble = Math.Sin(world.SnowmanWobble * 22) * world.SnowmanWobble * 9;
        double size = world.Scale * (0.35 + 0.65 * growth);
        At(draw, x, foot, size, wobble, () =>
        {
            draw.DrawDrawing(snowmanPicture);
            if (!world.HatOff)
            {
                draw.PushTransform(new MatrixTransform(Placed(1, -114, 1, 1, 5)));
                draw.DrawDrawing(ChristmasArt.TopHat);
                draw.Pop();
            }
        });
    }

    private void DrawSleigh(DrawingContext draw)
    {
        double x = world.SleighX, y = world.SleighY;
        At(draw, x, y, 1, 0, () =>
        {
            for (int i = 0; i < 2; i++)
            {
                double left = 130 + i * 56, hop = Math.Abs(Math.Sin(world.Time * 6 + i)) * 4;
                double stride = Math.Sin(world.Time * 12 + i) * 7;
                foreach (var (hip, sign) in new[] { (-12.0, 1), (-8.0, -1), (10.0, -1), (14.0, 1) })
                    draw.DrawLine(ChristmasArt.ReindeerLeg, new Point(left + hip, -26 - hop), new Point(left + hip + stride * sign, -2 - hop));
                At(draw, left, -hop, 1, 0, () => draw.DrawDrawing(reindeerPicture));
                if (i == 1)
                    DrawLight(draw, left + 38, -51 - hop, 2.8, 0, Brightness(0, false));
                else
                    draw.DrawEllipse(ChristmasArt.ReindeerLeg.Brush, null, new Point(left + 37, -51 - hop), 2.2, 2.2);
            }
            draw.DrawDrawing(sleighPicture);
        });
    }

    private void DrawGround(DrawingContext draw)
    {
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new Point(-4, world.Height + 4), true, true);
            for (double x = 0; x <= world.Width + ChristmasWorld.ColumnWidth; x += ChristmasWorld.ColumnWidth)
                path.LineTo(new Point(x, world.Surface(x)), true, true);
            path.LineTo(new Point(world.Width + 12, world.Height + 4), true, false);
        }
        draw.DrawGeometry(ChristmasArt.Snow, ChristmasArt.SnowEdge, ChristmasArt.Frozen(shape));
    }

    private static void DrawLedge(DrawingContext draw, Ledge ledge)
    {
        if (ledge.Snow < 0.5)
            return;
        double left = ledge.Left + 3, right = ledge.Right - 3, top = ledge.Top + 3, depth = ledge.Snow + 3;
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new Point(left, top), true, true);
            path.QuadraticBezierTo(new Point(left, top - depth), new Point(left + 12, top - depth), true, false);
            path.QuadraticBezierTo(new Point((left + right) / 2, top - depth - 1.5), new Point(right - 12, top - depth), true, false);
            path.QuadraticBezierTo(new Point(right, top - depth), new Point(right, top), true, false);
        }
        draw.DrawGeometry(ChristmasArt.Snow, ChristmasArt.SnowEdge, ChristmasArt.Frozen(shape));
    }

    private static void DrawBall(DrawingContext draw, Snowball ball)
    {
        var center = new Point(ball.X, ball.Y);
        draw.DrawEllipse(ChristmasArt.Snow, ChristmasArt.SnowEdge, center, ball.Radius, ball.Radius);
        for (int i = 0; i < 3; i++)
        {
            double angle = ball.Turn + i * 2.1, distance = ball.Radius * (0.35 + 0.12 * i);
            draw.DrawEllipse(ChristmasArt.SnowShade, null,
                new Point(ball.X + Math.Cos(angle) * distance, ball.Y + Math.Sin(angle) * distance), ball.Radius * 0.2, ball.Radius * 0.14);
        }
    }

    private static void DrawParticle(DrawingContext draw, Particle particle)
    {
        double left = particle.Life / particle.Duration;
        if (particle.Kind == ParticleKind.Snow)
        {
            draw.DrawEllipse(ChristmasArt.Snow, left > 0.4 ? ChristmasArt.SnowEdge : null, new Point(particle.X, particle.Y),
                particle.Size * (0.5 + left / 2), particle.Size * (0.5 + left / 2));
            return;
        }
        if (particle.Kind == ParticleKind.Firework)
        {
            double radius = particle.Size * Math.Min(1, left * 1.6);
            draw.DrawEllipse(ChristmasArt.Colors[particle.Color], null, new Point(particle.X, particle.Y), radius, radius);
            return;
        }
        double size = particle.Size * (0.4 + left) * 1.3;
        draw.PushTransform(new MatrixTransform(Placed(particle.X, particle.Y, size, size, particle.Life * 90)));
        draw.DrawGeometry(particle.Color == 3 ? ChristmasArt.Snow : ChristmasArt.Colors[1], null, SparkShape);
        draw.Pop();
    }

    private void DrawBubbles(DrawingContext draw)
    {
        // A small window has no room beside the text.
        if (world.Width < 860)
            return;
        if (world.SantaBubble.Remaining > 0 && world.SleighVisible)
            DrawBubble(draw, world.SantaBubble, world.SleighX + 58, world.SleighY - 92);
        if (world.SnowmanBubble.Remaining > 0 && world.SnowmanDown <= 0)
            DrawBubble(draw, world.SnowmanBubble, world.SnowmanX - 6, world.SnowmanFoot - 146 * world.Scale);
    }

    private void DrawBubble(DrawingContext draw, Bubble bubble, double x, double y)
    {
        var text = new FormattedText(T(bubble.TextKey), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 13, Ink,
            VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = 165, TextAlignment = TextAlignment.Center };
        double width = text.WidthIncludingTrailingWhitespace + 24, height = text.Height + 14;
        double left = Math.Clamp(x - width / 2, 6, Math.Max(6, world.Width - width - 6)), top = Math.Max(4, y - height);
        double tip = Math.Clamp(x, left + 14, left + width - 14);
        var tail = new StreamGeometry();
        using (var path = tail.Open())
        {
            path.BeginFigure(new Point(tip - 7, top + height - 1), true, true);
            path.LineTo(new Point(tip, top + height + 8), true, false);
            path.LineTo(new Point(tip + 7, top + height - 1), true, false);
        }
        draw.DrawRoundedRectangle(ChristmasArt.Snow, BubbleEdge, new Rect(left, top, width, height), 10, 10);
        draw.DrawGeometry(ChristmasArt.Snow, null, ChristmasArt.Frozen(tail));
        draw.DrawText(text, new Point(left + (width - 165) / 2, top + 7));
    }
}
