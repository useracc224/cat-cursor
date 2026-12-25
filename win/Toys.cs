using System.Drawing.Drawing2D;

namespace CatCursor;

enum ToyKind { yarn, mouse, feather, box, bowl }

/// Something the user puts out for the cat. Like the cat, it lives on a floor that is the whole screen, so nothing falls.
/// The movement is Toys.swift, line by line. Change both together.
sealed class Toy(ToyKind kind, P at)
{
    public static string Title(ToyKind k) => k switch
    {
        ToyKind.yarn => "Cuộn len", ToyKind.mouse => "Chuột dây cót", ToyKind.feather => "Cần câu lông vũ", ToyKind.box => "Hộp các-tông", _ => "Bát cá"
    };
    public static Game GameOf(ToyKind k) => k switch
    {
        ToyKind.yarn => Game.toyYarn, ToyKind.mouse => Game.toyMouse, ToyKind.feather => Game.toyFeather, ToyKind.box => Game.toyBox, _ => Game.toyBowl
    };
    /// Where it can be grabbed, points from `Pos`, y up. Null: nowhere.
    public static R? Body(ToyKind k) => k switch
    {
        ToyKind.yarn => new(-13, -2, 26, 26), ToyKind.mouse => new(-20, -2, 40, 24), ToyKind.feather => null, ToyKind.box => new(-44, -6, 88, 40), _ => new(-20, -4, 40, 24)
    };
    public const double String = 85; // of the feather

    public readonly ToyKind Kind = kind;
    public P Pos { get; private set; } = at;
    public P Vel { get; private set; }
    /// How far the yarn has rolled or the feather swings, radians.
    public double Angle { get; private set; }
    double swing, age, until = 1;
    P? last;
    public P? Held { get; private set; }
    /// How fast the pointer has been going lately, so that the cat's own blows do not count as waving.
    public double Waved { get; private set; }

    public bool Moving => Held != null || Vel != default || swing != 0;

    public void Hold(P from) { Held = new(Pos.X - from.X, Pos.Y - from.Y); Vel = default; }
    public void Release() { Held = null; if (Kind != ToyKind.yarn) Vel = default; until = age; }

    /// The cat hits it, coming from `p`.
    public void Hit(P p)
    {
        switch (Kind)
        {
            case ToyKind.yarn:
                double a = Math.Atan2(Pos.Y - p.Y, Pos.X - p.X) + Rand.In(-0.7, 0.7), v = Rand.In(350, 650);
                Vel = new(Math.Cos(a) * v, Math.Sin(a) * v); break;
            case ToyKind.mouse: Vel = default; until = age + 5; break; // caught
            case ToyKind.feather: swing += p.X < Pos.X ? 7 : -7; break;
        }
    }

    public void Tick(double dt, P pointer, R room)
    {
        var old = Pos; dt = Math.Max(dt, 0.001);
        age += dt;
        var before = last ?? pointer; last = pointer;
        if (Kind == ToyKind.feather)
        {
            Waved += (pointer.To(before) / dt - Waved) * Math.Min(1, dt * 5);
            swing += (-Angle * 45 - swing * 2.2) * dt - (pointer.X - before.X) * 0.05;
            Angle = Math.Min(Math.Max(Angle + swing * dt, -1.3), 1.3);
            if (Math.Abs(swing) < 0.03 && Math.Abs(Angle) < 0.01) { swing = 0; Angle = 0; }
            Pos = new(pointer.X + Math.Sin(Angle) * String, pointer.Y - Math.Cos(Angle) * String);
            return;
        }
        if (Held is { } h)
        {
            Pos = new(pointer.X + h.X, pointer.Y + h.Y);
            var k = Math.Min(1, dt * 14);
            Vel = new(Vel.X + ((Pos.X - old.X) / dt - Vel.X) * k, Vel.Y + ((Pos.Y - old.Y) / dt - Vel.Y) * k);
        }
        else
        {
            if (Kind == ToyKind.mouse)
            {
                if (age >= until)
                {
                    var a = Rand.In(0, 2 * Math.PI); var run = Vel == default;
                    Vel = run ? new(Math.Cos(a) * 190, Math.Sin(a) * 110) : default;
                    until = age + (run ? Rand.In(2, 4) : Rand.In(6, 14));
                }
                double turn = Math.Sin(age * 5) * 2 * dt, c = Math.Cos(turn), s = Math.Sin(turn);
                Vel = new(Vel.X * c - Vel.Y * s, Vel.X * s + Vel.Y * c);
            }
            Pos = new(Pos.X + Vel.X * dt, Pos.Y + Vel.Y * dt);
            if (Kind == ToyKind.yarn)
            {
                Vel = new(Vel.X * Math.Exp(-dt * 1.2), Vel.Y * Math.Exp(-dt * 1.2));
                if (Vel.To(default) < 10) Vel = default;
            }
            // Bounce off the sides of the screen.
            if (Pos.X < room.MinX) Vel = Vel with { X = Math.Abs(Vel.X) }; else if (Pos.X > room.MaxX) Vel = Vel with { X = -Math.Abs(Vel.X) };
            if (Pos.Y < room.MinY) Vel = Vel with { Y = Math.Abs(Vel.Y) }; else if (Pos.Y > room.MaxY) Vel = Vel with { Y = -Math.Abs(Vel.Y) };
        }
        Pos = new(Math.Min(Math.Max(Pos.X, room.MinX), room.MaxX), Math.Min(Math.Max(Pos.Y, room.MinY), room.MaxY));
        if (Kind == ToyKind.yarn) Angle -= (Pos.X - old.X) / 11;
    }

    /// Draws it with its foot at the origin, y up, with the white rim the cat has.
    public static void Draw(Graphics g, ToyKind kind, double angle = 0)
    {
        if (Body(kind) is { } b) g.Fill(Shape.Ellipse(b.MinX - 2, -9, b.W + 10, 13), Ink.Black(0.13));
        switch (kind)
        {
            case ToyKind.yarn:
            {
                var was = g.Save();
                g.TranslateTransform(0, 10); g.RotateTransform((float)(angle * 180 / Math.PI));
                g.Rim(Shape.Circle(0, 0, 11)); Ball(g, 11);
                g.Restore(was); break;
            }
            case ToyKind.mouse: // faces right
            {
                var body = new GraphicsPath(); body.AddBezier(-14, 0, -18, 22, 8, 20, 18, 2); body.CloseFigure();
                var tail = new GraphicsPath(); tail.AddBezier(-13, 3, -20, -2, -24, 14, -30, 8);
                var key = new GraphicsPath(FillMode.Winding); key.AddPath(Shape.Circle(-9, 20, 3.4), false); key.AddPath(Shape.Circle(-2, 21, 3.4), false); key.AddRectangle(new RectangleF(-6.5f, 13, 2.4f, 7));
                foreach (var p in new[] { body, tail, key }) g.Rim(p);
                g.Stroke(tail, Ink.Hex(0xD98A94), 2);
                g.Fill(key, Ink.Hex(0xE0AE3C)); g.Fill(body, Ink.Hex(0x9AA3AE));
                g.Fill(Shape.Circle(6, 14, 4.6), Ink.Hex(0x7E8893)); g.Fill(Shape.Circle(6, 14, 2.8), Ink.Hex(0xE9A9B1));
                g.Fill(Shape.Circle(12, 7.5, 1.4), Ink.Hex(0x202020)); g.Fill(Shape.Circle(18, 2.6, 1.8), Ink.Hex(0xD9707E));
                break;
            }
            case ToyKind.feather: // hangs from the origin
            {
                g.RotateTransform((float)(angle * 180 / Math.PI));
                g.Stroke(Shape.Line(0, 0, 0, -String + 16), Ink.Hex(0x8A8F98), 1.2);
                foreach (var (turn, hex) in new[] { (-0.45, 0x37A3A5), (0.45, 0xF08A4B), (0, 0xF2C14E) })
                {
                    var was = g.Save(); g.TranslateTransform(0, (float)(-String + 18)); g.RotateTransform((float)(turn * 180 / Math.PI));
                    var f = new GraphicsPath(); // two quadratic curves, raised to cubic
                    f.AddBezier(0, 0, 26 / 3f, -12, 26 / 3f, -68 / 3f, 0, -32); f.AddBezier(0, -32, -26 / 3f, -68 / 3f, -26 / 3f, -12, 0, 0); f.CloseFigure();
                    g.Rim(f); g.Fill(f, Ink.Hex(hex)); g.Stroke(Shape.Line(0, 0, 0, -28), Color.FromArgb(153, 255, 255, 255), 1);
                    g.Restore(was);
                }
                g.Fill(Shape.Circle(0, -String + 18, 3.5), Ink.Hex(0xD9707E));
                break;
            }
            case ToyKind.box:
                g.ScaleTransform((float)Brain.Scale, (float)Brain.Scale); BoxBack(g); BoxFront(g); break;
            case ToyKind.bowl:
            {
                GraphicsPath bowl = Shape.Polygon(-20, 11, 20, 11, 14, -3, -14, -3), top = Shape.Ellipse(-20, 6, 40, 10);
                var fish = new GraphicsPath(FillMode.Winding); fish.AddPath(Shape.Ellipse(-11, 10, 20, 10), false); fish.AddPath(Shape.Polygon(7, 15, 15, 21, 15, 10), false);
                foreach (var p in new[] { bowl, top, fish }) g.Rim(p);
                g.Fill(bowl, Ink.Hex(0x4C86C6)); g.Fill(top, Ink.Hex(0x37659A)); g.Fill(fish, Ink.Hex(0xF08A4B)); g.Fill(Shape.Circle(-6, 16, 1.2), Ink.Hex(0x202020));
                g.Fill(Shape.Polygon(-20, 11, 20, 11, 18.5, 7.5, -18.5, 7.5), Ink.Hex(0x6FA3DB)); break;
            }
        }
    }

    /// A ball of yarn around the origin.
    public static void Ball(Graphics g, double r)
    {
        var was = g.Save();
        g.Fill(Shape.Circle(0, 0, r), Ink.Hex(0xED5466));
        g.SetClip(Shape.Circle(0, 0, r), CombineMode.Intersect);
        for (var i = -1; i <= 1; i++) g.Stroke(Shape.Ellipse(i * r * 0.55 - r * 1.5, -r * 1.5, 2 * r, 3 * r), Ink.Hex(0xC73345), r * 0.13);
        g.Restore(was);
    }

    // The box is in the cat's units, because the cat's own picture includes it while the cat sits inside.
    static readonly GraphicsPath front = Shape.Polygon(-50, 34, 50, 34, 47, -7, -47, -7), flaps = Flaps();
    static GraphicsPath Flaps()
    {
        var p = new GraphicsPath(); p.AddPath(Shape.Polygon(-50, 34, -44, 46, -60, 40, -65, 27), false); p.AddPath(Shape.Polygon(50, 34, 44, 46, 60, 40, 65, 27), false); return p;
    }
    public static void BoxBack(Graphics g)
    {
        var back = Shape.Polygon(-50, 32, 50, 32, 44, 46, -44, 46);
        g.Rim(back); g.Rim(front); g.Rim(flaps); g.Fill(back, Ink.Hex(0x7A5230));
    }
    public static void BoxFront(Graphics g)
    {
        g.Fill(front, Ink.Hex(0xC99A62)); g.Fill(flaps, Ink.Hex(0xDDB27A));
        g.Fill(Shape.Polygon(-7, 34, 7, 34, 7, 18, -7, 18), Ink.Hex(0xE9D3A5));
        g.Stroke(front, Ink.Hex(0xA87A45), 1.2);
    }
}
