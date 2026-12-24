namespace PaperlessScan.Christmas;

internal enum BallState { Held, Flying, Resting }
internal enum ParticleKind { Snow, Spark, Firework }

internal sealed class Flake
{
    public double X, Y, Radius, Fall, Drift, Lift, Phase;
}

internal sealed class Snowball
{
    public double X, Y, SpeedX, SpeedY, Radius, Turn;
    public BallState State;
    public bool FromSnowman;
}

internal sealed class Particle
{
    public double X, Y, SpeedX, SpeedY, Size, Life, Duration;
    public ParticleKind Kind;
    public int Color;
}

internal sealed class Gift
{
    public double X, Y, SpeedY, Age;
    public bool Landed;
    public int Color;
}

internal sealed class Tree(double position, double scale)
{
    public double Position { get; } = position;
    public double Scale { get; } = scale;
    public double X, Shake;
}

internal sealed class Ledge(object key)
{
    public object Key { get; } = key;
    public double Left, Top, Right, Bottom, Snow;
}

internal sealed class Bubble
{
    public string TextKey = "";
    public double Remaining;
}

/// <summary>The snow, snowballs and figures. Distances are in pixels and times in seconds.</summary>
internal sealed class ChristmasWorld(Random random)
{
    public const double ColumnWidth = 8;
    public const double SleighWidth = 236;
    private const double Gravity = 900;
    private const double MaximumBall = 30;
    private const double LedgeSnow = 6;
    private const int MaximumParticles = 260;
    private static readonly string[] SnowmanReplies = ["ChristmasHit1", "ChristmasHit2", "ChristmasHit3"];

    private double[] snow = [];
    private double mouseX, mouseY, lastMouseX, mouseSpeedX, mouseSpeedY, lastMouseY;
    private bool mouseInside;
    private double heldTime, heldDistance, revenge, rollingHint, sleighWait = 5, fireworks, nextFirework;
    private bool giftDropped, rollingHintShown;

    public double Width { get; private set; }
    public double Height { get; private set; }
    public double Time { get; private set; }
    public double Scale { get; private set; } = 1;
    public List<Flake> Flakes { get; } = [];
    public List<Snowball> Balls { get; } = [];
    public List<Particle> Particles { get; } = [];
    public List<Gift> Gifts { get; } = [];
    public List<Ledge> Ledges { get; } = [];
    public IReadOnlyList<Tree> Trees { get; } = [new(0.075, 1.1), new(0.185, 0.72), new(0.945, 0.92)];
    public Bubble SnowmanBubble { get; } = new() { TextKey = "ChristmasHint", Remaining = 12 };
    public Bubble SantaBubble { get; } = new();
    public Snowball? Held { get; private set; }

    public double SnowmanX => Width * 0.835;
    public double SnowmanWobble { get; private set; }
    public int SnowmanHits { get; private set; }

    /// <summary>Zero while the snowman stands. Otherwise the time until he is rebuilt.</summary>
    public double SnowmanDown { get; private set; }

    /// <summary>Grows from 0 to 1 while the snowman is rebuilt.</summary>
    public double SnowmanGrowth { get; private set; } = 1;
    public double HatX { get; private set; }
    public double HatY { get; private set; }
    public double HatTurn { get; private set; }
    public bool HatOff { get; private set; }
    private double hatSpeedX, hatSpeedY;
    private bool hatLanded;

    public bool SleighVisible { get; private set; }
    public double SleighX { get; private set; }
    public double SleighY => Height - 40 - Math.Abs(Math.Sin(Time * 5)) * 4;

    public void Resize(double width, double height)
    {
        if (width < 50 || height < 50)
            return;
        double oldWidth = Width;
        var oldSnow = snow;
        Width = width;
        Height = height;
        Scale = Math.Clamp(height / 560, 0.62, 1.15);
        snow = new double[(int)(width / ColumnWidth) + 2];
        for (int i = 0; i < snow.Length; i++)
            snow[i] = oldSnow.Length == 0 ? 7 + random.NextDouble() * 2 : oldSnow[Math.Min(i * oldSnow.Length / snow.Length, oldSnow.Length - 1)];
        foreach (var tree in Trees)
            tree.X = tree.Position * width;

        int count = (int)Math.Clamp(width * height / 6000, 45, 120);
        while (Flakes.Count > count)
            Flakes.RemoveAt(Flakes.Count - 1);
        foreach (var flake in Flakes)
        {
            flake.X *= width / Math.Max(1, oldWidth);
            flake.Y = Math.Min(flake.Y, height - 60);
        }
        while (Flakes.Count < count)
            Flakes.Add(NewFlake(random.NextDouble() * height * 0.9));
        Balls.RemoveAll(ball => ball.X > width);
        Gifts.RemoveAll(gift => gift.X > width);
        if (HatOff)
            HatX = Math.Min(HatX, width - 20);
    }

    /// <summary>The top edge of the snow on the ground.</summary>
    public double Surface(double x)
    {
        if (snow.Length < 2)
            return Height;
        double column = Math.Clamp(x / ColumnWidth, 0, snow.Length - 1.001);
        int left = (int)column;
        double depth = snow[left] + (snow[left + 1] - snow[left]) * (column - left);
        return Ground(x) - depth;
    }

    public double AverageSnow => snow.Length == 0 ? 0 : snow.Average();

    private double Ground(double x) => Height - 15 - 6 * Math.Sin(x / 130 + 0.6) - 3 * Math.Sin(x / 47);

    private double DeepestSnow => Math.Min(36, Height * 0.07);

    public void MoveMouse(double x, double y)
    {
        if (!mouseInside)
        {
            lastMouseX = x;
            lastMouseY = y;
        }
        mouseX = x;
        mouseY = y;
        mouseInside = true;
    }

    public void LeaveMouse() => mouseInside = false;

    public void Press(double x, double y)
    {
        MoveMouse(x, y);
        if (Held is not null)
            Release();
        if (TouchesSleigh(x, y, 6))
        {
            GreetFromSanta();
            return;
        }
        var ball = Balls.LastOrDefault(item => item.State == BallState.Resting
            && Math.Pow(item.X - x, 2) + Math.Pow(item.Y - y, 2) < Math.Pow(item.Radius + 12, 2));
        if (ball is null)
        {
            if (Gifts.FirstOrDefault(gift => Math.Abs(gift.X - x) < 16 && y > gift.Y - 30 && y < gift.Y + 6) is { } present)
            {
                Gifts.Remove(present);
                Explode(present.X, present.Y - 12, 34, 190);
                return;
            }
            if (Trees.FirstOrDefault(tree => TouchesTree(tree, x, y)) is { } clickedTree)
            {
                ShakeTree(clickedTree);
                return;
            }
            ball = new Snowball { X = x, Y = y, Radius = 8 };
            Balls.Add(ball);
        }
        ball.State = BallState.Held;
        ball.SpeedX = ball.SpeedY = 0;
        Held = ball;
        heldTime = heldDistance = 0;
        mouseSpeedX = mouseSpeedY = 0;
        lastMouseX = x;
        lastMouseY = y;
    }

    /// <summary>Whirls the snow like a snow globe when the window moves.</summary>
    public void Whirl(double movedX, double movedY)
    {
        double strength = Math.Min(60, Math.Sqrt(movedX * movedX + movedY * movedY));
        foreach (var flake in Flakes)
        {
            flake.Drift -= Math.Clamp(movedX, -60, 60) * Between(2, 7);
            flake.Lift = Math.Min(260, flake.Lift + strength * Between(0.5, 5));
        }
        for (int i = 0; i < strength / 8; i++)
        {
            double x = Between(0, Width);
            AddParticle(ParticleKind.Snow, x, Surface(x) - 2, Between(-60, 60) - movedX, -Between(80, 330), Between(1.5, 4), 1.6);
        }
    }

    /// <summary>Small fireworks for a document that arrived in Paperless.</summary>
    public void Celebrate()
    {
        fireworks = 5;
        nextFirework = 0;
        Say(SnowmanBubble, "ChristmasSent", 6);
    }

    public void Release()
    {
        if (Held is not { } ball)
            return;
        Held = null;
        if (heldTime < 0.5 && heldDistance < 8)
        {
            ThrowAt(ball, SnowmanX, Height - (34 + 62 * Scale));
            return;
        }
        double speed = Math.Sqrt(mouseSpeedX * mouseSpeedX + mouseSpeedY * mouseSpeedY);
        if (ball.Y >= Surface(ball.X) - ball.Radius - 2 && (speed < 160 || mouseSpeedY > -60))
        {
            ball.State = BallState.Resting;
            ball.SpeedX = Math.Clamp(mouseSpeedX, -420, 420) * 0.6;
            return;
        }
        double limit = Math.Min(1, 1500 / Math.Max(1, speed));
        ball.SpeedX = mouseSpeedX * limit;
        ball.SpeedY = mouseSpeedY * limit;
        ball.State = BallState.Flying;
    }

    private static void ThrowAt(Snowball ball, double x, double y)
    {
        double distance = Math.Sqrt(Math.Pow(x - ball.X, 2) + Math.Pow(y - ball.Y, 2));
        double time = Math.Clamp(distance / 560, 0.35, 1.1);
        ball.SpeedX = (x - ball.X) / time;
        ball.SpeedY = (y - ball.Y - 0.5 * Gravity * time * time) / time;
        ball.State = BallState.Flying;
    }

    public void SetLedges(IReadOnlyList<(object Key, double Left, double Top, double Right, double Bottom)> current)
    {
        Ledges.RemoveAll(ledge => !current.Any(item => ReferenceEquals(item.Key, ledge.Key)));
        foreach (var (key, left, top, right, bottom) in current)
        {
            var ledge = Ledges.FirstOrDefault(item => ReferenceEquals(item.Key, key));
            if (ledge is null)
                Ledges.Add(ledge = new Ledge(key) { Snow = 1.5 });
            (ledge.Left, ledge.Top, ledge.Right, ledge.Bottom) = (left, top, right, bottom);
        }
    }

    public void HoverButton(object key)
    {
        if (Ledges.FirstOrDefault(item => ReferenceEquals(item.Key, key)) is { } ledge)
            SparkleAround(ledge, 16, 45);
    }

    public void ClickButton(object key)
    {
        if (Ledges.FirstOrDefault(item => ReferenceEquals(item.Key, key)) is not { } ledge)
            return;
        SparkleAround(ledge, 26, 130);
        for (int i = 0; i < ledge.Snow * 5; i++)
        {
            bool left = random.Next(2) == 0;
            AddParticle(ParticleKind.Snow, left ? ledge.Left : ledge.Right, ledge.Top,
                (left ? -1 : 1) * Between(20, 120), Between(-120, -20), Between(2, 4), 1.4);
        }
        ledge.Snow = 0;
    }

    private void SparkleAround(Ledge ledge, int count, double speed)
    {
        for (int i = 0; i < count; i++)
        {
            bool side = random.Next(3) == 0;
            double x = side ? (random.Next(2) == 0 ? ledge.Left - 3 : ledge.Right + 3) : Between(ledge.Left, ledge.Right);
            double y = side ? Between(ledge.Top, ledge.Bottom) : (random.Next(2) == 0 ? ledge.Top - 3 : ledge.Bottom + 3);
            double centerX = (ledge.Left + ledge.Right) / 2, centerY = (ledge.Top + ledge.Bottom) / 2;
            double length = Math.Max(1, Math.Sqrt(Math.Pow(x - centerX, 2) + Math.Pow(y - centerY, 2)));
            AddParticle(ParticleKind.Spark, x, y, (x - centerX) / length * speed, (y - centerY) / length * speed - 20,
                Between(3, 6), Between(0.5, 1));
        }
    }

    public void Step(double seconds)
    {
        if (Width == 0)
            return;
        seconds = Math.Clamp(seconds, 0.001, 0.06);
        Time += seconds;
        StepMouse(seconds);
        StepFlakes(seconds);
        StepSnow(seconds);
        for (int i = Balls.Count - 1; i >= 0; i--)
        {
            if (!StepBall(Balls[i], seconds))
                Balls.RemoveAt(i);
        }
        while (Balls.Count(ball => ball.State == BallState.Resting) > 5)
            Balls.Remove(Balls.First(ball => ball.State == BallState.Resting));
        StepFireworks(seconds);
        StepParticles(seconds);
        StepSnowman(seconds);
        StepSleigh(seconds);
        foreach (var tree in Trees)
            tree.Shake = Math.Max(0, tree.Shake - seconds);
        SnowmanBubble.Remaining = Math.Max(0, SnowmanBubble.Remaining - seconds);
        SantaBubble.Remaining = Math.Max(0, SantaBubble.Remaining - seconds);
    }

    private void StepMouse(double seconds)
    {
        double movedX = mouseX - lastMouseX, movedY = mouseY - lastMouseY;
        mouseSpeedX += (movedX / seconds - mouseSpeedX) * 0.45;
        mouseSpeedY += (movedY / seconds - mouseSpeedY) * 0.45;
        double moved = Math.Sqrt(movedX * movedX + movedY * movedY);

        if (Held is { } ball)
        {
            heldTime += seconds;
            heldDistance += moved;
            double x = Math.Clamp(mouseX, 0, Width);
            double surface = Surface(x);
            if (mouseY > surface - ball.Radius - 14)
            {
                double rolled = x - ball.X;
                ball.X = x;
                ball.Turn += rolled / ball.Radius;
                int column = (int)Math.Clamp(x / ColumnWidth, 0, snow.Length - 1);
                if (snow[column] > 1)
                {
                    ball.Radius = Math.Min(MaximumBall, ball.Radius + Math.Abs(rolled) * 0.02);
                    for (int i = Math.Max(0, column - 1); i <= Math.Min(snow.Length - 1, column + 1); i++)
                        snow[i] = Math.Max(1, snow[i] - Math.Abs(rolled) * 0.05);
                }
                ball.Y = Surface(x) - ball.Radius;
            }
            else
            {
                ball.X = x;
                ball.Y = mouseY;
            }
        }
        else if (mouseInside && moved > 5 && random.NextDouble() < 0.4)
        {
            AddParticle(ParticleKind.Spark, mouseX + Between(-6, 6), mouseY + Between(-6, 6), Between(-15, 15), Between(5, 30),
                Between(2, 4.5), Between(0.4, 0.8));
        }
        lastMouseX = mouseX;
        lastMouseY = mouseY;
    }

    private void StepFlakes(double seconds)
    {
        for (int i = 0; i < Flakes.Count; i++)
        {
            var flake = Flakes[i];
            if (mouseInside)
            {
                double distanceX = flake.X - mouseX, distanceY = flake.Y - mouseY;
                double distance = Math.Sqrt(distanceX * distanceX + distanceY * distanceY);
                if (distance < 85)
                {
                    double strength = 1 - distance / 85;
                    flake.Drift += (mouseSpeedX * 0.9 + distanceX / Math.Max(4, distance) * 60) * strength * seconds * 5;
                }
            }
            flake.Drift = Math.Clamp(flake.Drift * Math.Exp(-1.6 * seconds), -260, 260);
            flake.Lift *= Math.Exp(-1.6 * seconds);
            double oldY = flake.Y;
            flake.X += (Math.Sin(Time * 0.9 + flake.Phase) * 14 + flake.Drift) * seconds;
            flake.Y = Math.Max(-12, flake.Y + (flake.Fall - flake.Lift) * seconds);
            if (flake.X < -10)
                flake.X = Width + 8;
            else if (flake.X > Width + 10)
                flake.X = -8;

            var ledge = Ledges.FirstOrDefault(item => oldY < item.Top && flake.Y >= item.Top
                && flake.X > item.Left + 6 && flake.X < item.Right - 6);
            if (ledge is not null)
                ledge.Snow = Math.Min(LedgeSnow, ledge.Snow + flake.Radius * 0.06);
            else if (flake.Y >= Surface(flake.X))
                AddSnow(flake.X, flake.Radius * 0.15);
            else
                continue;
            Flakes[i] = NewFlake(-10);
        }
    }

    private Flake NewFlake(double y) => new()
    {
        X = random.NextDouble() * Width,
        Y = y,
        Radius = Between(1.5, 4.2),
        Fall = Between(28, 68),
        Phase = Between(0, 6.28),
    };

    private void AddSnow(double x, double depth)
    {
        int column = (int)Math.Clamp(x / ColumnWidth, 0, snow.Length - 1);
        for (int i = Math.Max(0, column - 1); i <= Math.Min(snow.Length - 1, column + 1); i++)
            snow[i] = Math.Min(DeepestSnow, snow[i] + depth);
    }

    private void StepSnow(double seconds)
    {
        double left = snow[0];
        for (int i = 0; i < snow.Length; i++)
        {
            double right = snow[Math.Min(i + 1, snow.Length - 1)];
            double own = snow[i];
            snow[i] += ((left + right) / 2 - own) * Math.Min(0.5, 0.7 * seconds);
            left = own;
        }
    }

    private bool StepBall(Snowball ball, double seconds)
    {
        if (ball.State == BallState.Held)
            return true;
        if (ball.State == BallState.Resting)
        {
            ball.SpeedX *= Math.Exp(-1.8 * seconds);
            ball.X = Math.Clamp(ball.X + ball.SpeedX * seconds, ball.Radius, Math.Max(ball.Radius, Width - ball.Radius));
            ball.Turn += ball.SpeedX * seconds / ball.Radius;
            double rest = Surface(ball.X) - ball.Radius;
            ball.Y = ball.Y < rest - 1 ? Math.Min(rest, ball.Y + 260 * seconds) : rest;
            if (Math.Abs(ball.SpeedX) > 60 && TouchesSnowman(ball))
            {
                Burst(ball);
                HitSnowman(ball);
                return false;
            }
            return true;
        }

        // Use short steps so a fast ball cannot pass through a figure.
        const int parts = 4;
        for (int i = 0; i < parts; i++)
        {
            double part = seconds / parts;
            ball.SpeedY += Gravity * part;
            ball.X += ball.SpeedX * part;
            ball.Y += ball.SpeedY * part;
            ball.Turn += ball.SpeedX * part / 20;
            if (ball.X < -60 || ball.X > Width + 60)
                return false;

            if (ball.FromSnowman)
            {
                if (mouseInside && Math.Pow(ball.X - mouseX, 2) + Math.Pow(ball.Y - mouseY, 2) < 400 && ball.SpeedY > -200)
                {
                    Burst(ball);
                    return false;
                }
            }
            else if (TouchesSnowman(ball))
            {
                Burst(ball);
                HitSnowman(ball);
                return false;
            }
            else if (TouchesSleigh(ball.X, ball.Y, ball.Radius))
            {
                Burst(ball);
                GreetFromSanta();
                return false;
            }
            else if (Trees.FirstOrDefault(tree => TouchesTree(tree, ball.X, ball.Y)) is { } hitTree)
            {
                Burst(ball);
                ShakeTree(hitTree);
                return false;
            }

            if (ball.Y >= Surface(ball.X) - ball.Radius * 0.4)
            {
                ball.Y = Surface(ball.X) - ball.Radius * 0.4;
                Burst(ball);
                AddSnow(ball.X, ball.Radius * 0.25);
                return false;
            }
        }
        return true;
    }

    private bool TouchesSnowman(Snowball ball)
    {
        if (SnowmanDown > 0 || SnowmanGrowth < 1)
            return false;
        double foot = SnowmanFoot;
        foreach (var (height, radius) in new[] { (27.0, 30.0), (70.0, 22.0), (102.0, 16.0) })
        {
            double reach = radius * Scale + ball.Radius * 0.7;
            if (Math.Pow(ball.X - SnowmanX, 2) + Math.Pow(ball.Y - (foot - height * Scale), 2) < reach * reach)
                return true;
        }
        return false;
    }

    public double SnowmanFoot => Surface(SnowmanX) + 7;
    public double TreeFoot(Tree tree) => Surface(tree.X) + 6;

    private bool TouchesSleigh(double x, double y, double margin) => SleighVisible
        && x > SleighX - margin && x < SleighX + SleighWidth + margin && y > SleighY - 84 - margin && y < SleighY + margin;

    private bool TouchesTree(Tree tree, double x, double y)
    {
        double size = Scale * tree.Scale;
        double up = (TreeFoot(tree) - y) / (158 * size);
        return up is > 0.08 and < 1 && Math.Abs(x - tree.X) < 54 * size * (1 - up);
    }

    private void ShakeTree(Tree tree)
    {
        tree.Shake = 1.6;
        double size = Scale * tree.Scale;
        for (int i = 0; i < 26; i++)
        {
            double up = random.NextDouble();
            AddParticle(ParticleKind.Snow, tree.X + Between(-50, 50) * size * (1 - up), TreeFoot(tree) - (20 + 130 * up) * size,
                Between(-40, 40), Between(-30, 40), Between(2, 4.5), 1.5);
        }
    }

    private void HitSnowman(Snowball ball)
    {
        SnowmanHits++;
        SnowmanWobble = 1;
        Say(SnowmanBubble, SnowmanReplies[random.Next(SnowmanReplies.Length)], 1.8);
        if (!HatOff)
        {
            HatOff = true;
            HatX = SnowmanX;
            HatY = SnowmanFoot - 128 * Scale;
            hatSpeedX = Math.Clamp(ball.SpeedX * 0.35, -170, 170);
            hatSpeedY = -330;
            hatLanded = false;
        }
        if (SnowmanHits >= 3 || ball.Radius >= 18)
        {
            for (int i = 0; i < 70; i++)
            {
                AddParticle(ParticleKind.Snow, SnowmanX + Between(-24, 24) * Scale, SnowmanFoot - Between(5, 115) * Scale,
                    Between(-190, 190), Between(-280, 40), Between(3, 8), Between(0.8, 1.5));
            }
            AddSnow(SnowmanX, 5);
            SnowmanDown = 4.5;
            SnowmanBubble.Remaining = 0;
            revenge = 0;
        }
        else if (mouseInside)
        {
            revenge = 0.9;
            if (!rollingHintShown)
                rollingHint = 3.5;
        }
    }

    private void StepSnowman(double seconds)
    {
        SnowmanWobble = Math.Max(0, SnowmanWobble - seconds * 0.9);
        if (rollingHint > 0 && (rollingHint -= seconds) <= 0 && SnowmanDown <= 0 && !rollingHintShown)
        {
            rollingHintShown = true;
            Say(SnowmanBubble, "ChristmasRollHint", 7);
        }
        if (HatOff && !hatLanded)
        {
            hatSpeedY += Gravity * seconds;
            HatX = Math.Clamp(HatX + hatSpeedX * seconds, 20, Math.Max(20, Width - 20));
            HatY += hatSpeedY * seconds;
            hatLanded = HatY >= Surface(HatX) - 4;
            HatTurn += hatSpeedX * seconds * 2;
        }
        else if (HatOff)
        {
            HatY = Surface(HatX) - 4;
            HatTurn = 0;
        }

        if (SnowmanDown > 0)
        {
            SnowmanDown -= seconds;
            if (SnowmanDown <= 0)
            {
                SnowmanDown = 0;
                SnowmanGrowth = 0;
                SnowmanHits = 0;
            }
        }
        else if (SnowmanGrowth < 1)
        {
            SnowmanGrowth = Math.Min(1, SnowmanGrowth + seconds * 0.8);
            if (SnowmanGrowth >= 1)
            {
                HatOff = false;
                Say(SnowmanBubble, "ChristmasBack", 3);
            }
        }
        else if (revenge > 0)
        {
            revenge -= seconds;
            if (revenge <= 0 && mouseInside && Balls.Count < 12)
            {
                var ball = new Snowball { X = SnowmanX - 34 * Scale, Y = SnowmanFoot - 84 * Scale, Radius = 7, FromSnowman = true };
                ThrowAt(ball, mouseX, mouseY);
                Balls.Add(ball);
            }
        }
    }

    private void StepSleigh(double seconds)
    {
        if (!SleighVisible)
        {
            sleighWait -= seconds;
            if (sleighWait <= 0)
            {
                SleighVisible = true;
                SleighX = -SleighWidth - 10;
                giftDropped = false;
            }
        }
        else
        {
            SleighX += 95 * seconds;
            if (!giftDropped && SleighX > Width * 0.3)
            {
                giftDropped = true;
                DropGift();
            }
            if (SleighX > Width + 10)
            {
                SleighVisible = false;
                sleighWait = Between(9, 18);
            }
        }

        for (int i = Gifts.Count - 1; i >= 0; i--)
        {
            var gift = Gifts[i];
            gift.Age += seconds;
            double rest = Surface(gift.X) + 3;
            if (!gift.Landed)
            {
                gift.SpeedY += Gravity * 0.6 * seconds;
                gift.Y += gift.SpeedY * seconds;
                gift.Landed = gift.Y >= rest;
            }
            else
            {
                gift.Y = rest;
            }
            if (gift.Age > 90 || Gifts.Count > 8)
                Gifts.RemoveAt(i);
        }
    }

    private void GreetFromSanta()
    {
        Say(SantaBubble, "ChristmasSanta", 2.4);
        DropGift();
    }

    private void DropGift()
    {
        if (SleighX > 0 && SleighX < Width - 20)
            Gifts.Insert(0, new Gift { X = SleighX + 8, Y = SleighY - 40, SpeedY = -170, Color = random.Next(3) });
    }

    private static void Say(Bubble bubble, string key, double seconds)
    {
        bubble.TextKey = key;
        bubble.Remaining = seconds;
    }

    private void StepFireworks(double seconds)
    {
        if (fireworks <= 0)
            return;
        fireworks -= seconds;
        nextFirework -= seconds;
        if (nextFirework > 0)
            return;
        nextFirework = 0.55;
        double x = random.Next(2) == 0 ? Between(0.07, 0.27) : Between(0.73, 0.93);
        Explode(x * Width, Between(0.17, 0.45) * Height, 40, 150);
    }

    private void Explode(double x, double y, int count, double speed)
    {
        int color = random.Next(4);
        for (int i = 0; i < count; i++)
        {
            double angle = Between(0, 6.28), strength = speed * Math.Sqrt(Between(0.05, 1));
            AddParticle(ParticleKind.Firework, x, y, Math.Cos(angle) * strength, Math.Sin(angle) * strength - 30,
                Between(2, 3.6), Between(0.8, 1.5));
            Particles[^1].Color = i % 3 == 0 ? 1 : color;
        }
    }

    private void Burst(Snowball ball)
    {
        for (int i = 0; i < 10 + ball.Radius; i++)
        {
            AddParticle(ParticleKind.Snow, ball.X, ball.Y, Between(-150, 150) + ball.SpeedX * 0.12, Between(-190, 50),
                Between(1.5, 2 + ball.Radius * 0.22), Between(0.5, 1.1));
        }
    }

    private void AddParticle(ParticleKind kind, double x, double y, double speedX, double speedY, double size, double duration)
    {
        if (Particles.Count >= MaximumParticles)
            Particles.RemoveAt(0);
        Particles.Add(new Particle
        {
            Kind = kind, X = x, Y = y, SpeedX = speedX, SpeedY = speedY, Size = size,
            Life = duration, Duration = duration, Color = random.Next(4),
        });
    }

    private void StepParticles(double seconds)
    {
        for (int i = Particles.Count - 1; i >= 0; i--)
        {
            var particle = Particles[i];
            particle.Life -= seconds;
            if (particle.Kind == ParticleKind.Snow)
                particle.SpeedY += Gravity * 0.6 * seconds;
            else if (particle.Kind == ParticleKind.Firework)
                particle.SpeedY += 90 * seconds;
            particle.X += particle.SpeedX * seconds;
            particle.Y += particle.SpeedY * seconds;
            if (particle.Life <= 0 || (particle.Kind == ParticleKind.Snow && particle.SpeedY > 0 && particle.Y > Surface(particle.X)))
                Particles.RemoveAt(i);
        }
    }

    private double Between(double low, double high) => low + random.NextDouble() * (high - low);
}
