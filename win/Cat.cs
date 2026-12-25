using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.ClearScript;
using Microsoft.ClearScript.JavaScript;
using Microsoft.ClearScript.V8;

namespace CatCursor;

/// Runs the author's skeleton (black-cat.js) through cat.js and turns the drawing it records into pictures.
sealed class Cat : IDisposable
{
    /// Premultiplied pixels and their place in the canvas, y down.
    public sealed record Picture(int[] Pixels, Rectangle Frame);

    public static readonly SizeF Canvas = new(220, 170);
    public static readonly P Feet = new(110, 40); // from the lower left corner

    /// How far `Extras` reaches beyond the cat in poses that are cached, in the canvas, y down.
    static readonly Dictionary<Pose, RectangleF> extras = Reach();
    static Dictionary<Pose, RectangleF> Reach()
    {
        var floor = (float)(Canvas.Height - Feet.Y); float x = (float)Feet.X;
        RectangleF box = new(x - 56, floor - 42, 112, 52), above = new(x - 60, 0, 120, 80);
        return new()
        {
            [Pose.yarn] = new(x - 70, floor - 15, 140, 40), [Pose.boxed] = box, [Pose.boxNap] = box,
            [Pose.love] = above, [Pose.starry] = above, [Pose.ponder] = above, [Pose.sulk] = above, [Pose.shock] = above, [Pose.speechless] = above, [Pose.melt] = above, [Pose.fired] = above,
            [Pose.butterfly] = new(x - 50, 0, 100, 60), [Pose.dance] = above
        };
    }

    readonly V8ScriptEngine js = new();
    readonly ScriptObject step, paint;
    readonly ITypedArray<double> ops, head;
    readonly double[] op = new double[120000], at = new double[3];
    readonly Dictionary<string, Picture> drawn = [];
    long cached;

    public Cat()
    {
        foreach (var name in new[] { "black-cat.js", "faces.js", "cat.js" })
        {
            using var s = new StreamReader(typeof(Cat).Assembly.GetManifestResourceStream(name)!);
            js.Execute(name, s.ReadToEnd());
        }
        step = (ScriptObject)js.Evaluate("step"); paint = (ScriptObject)js.Evaluate("paint");
        ops = (ITypedArray<double>)js.Evaluate("ops"); head = (ITypedArray<double>)js.Evaluate("out");
    }
    public void Dispose() => js.Dispose();

    /// The picture for this moment. Loops come from the cache once each of their frames has been drawn.
    public Picture Draw(double dt, Brain b, double scale)
    {
        var name = (string)step.Invoke(false, dt, b.Pose.ToString(), b.PoseTime, b.Heading, b.Speed / Brain.Scale, b.Effort, b.Sway);
        var key = $"{name} @{scale}";
        if (name != "" && drawn.TryGetValue(key, out var old)) return old;

        P? grip = b.Pose switch
        {
            Pose.tug => new(Brain.SideGrip.X * (b.FacingRight ? 1 : -1), Brain.SideGrip.Y),
            Pose.hang or Pose.carry => new(0, Brain.HangGrip),
            Pose.scruff => new(0, Brain.ScruffGrip),
            Pose.perch => new(Brain.PerchGrip * (b.FacingRight ? 1 : -1), 0),
            _ => null
        };
        paint.Invoke(false, Brain.Scale, Feet.X, Canvas.Height - Feet.Y, grip?.X ?? double.NaN, grip?.Y ?? double.NaN);
        head.Read(0, 3, at, 0);
        var n = (int)at[2]; ops.Read(0, (ulong)n, op, 0);
        var steps = Replay(n);

        // Cached pictures are cut to size; one-offs may carry marks outside the drawing, so they keep the whole canvas.
        var area = new RectangleF(0, 0, Canvas.Width, Canvas.Height);
        if (name != "")
        {
            var used = steps.Select(s => { var r = s.Path.GetBounds(); r.Inflate(s.Width + 1, s.Width + 1); return r; }).Aggregate(RectangleF.Union);
            if (extras.TryGetValue(b.Pose, out var more)) used = RectangleF.Union(used, more);
            area.Intersect(used);
        }
        var k = (float)scale;
        var frame = Rectangle.FromLTRB((int)(area.Left * k), (int)(area.Top * k), (int)Math.Ceiling(area.Right * k), (int)Math.Ceiling(area.Bottom * k));
        var pixels = new int[frame.Width * frame.Height];
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            using var image = new Bitmap(frame.Width, frame.Height, frame.Width * 4, PixelFormat.Format32bppPArgb, pin.AddrOfPinnedObject());
            using var g = Ink.Canvas(image);
            g.TranslateTransform(-frame.X, -frame.Y); g.ScaleTransform(k, k);
            void ToFeet() { g.TranslateTransform((float)Feet.X, (float)(Canvas.Height - Feet.Y)); g.ScaleTransform((float)Brain.Scale, (float)-Brain.Scale); }
            var plain = g.Save();
            if (b.Pose is Pose.boxed or Pose.boxNap) // the cat is between the back and the front of the box
            {
                var back = g.Save(); ToFeet(); Toy.BoxBack(g); g.Restore(back);
                var s = (float)Brain.Scale; g.SetClip(new RectangleF((float)Feet.X - 48 * s, (float)(Canvas.Height - Feet.Y) - 194 * s, 96 * s, 200 * s));
            }
            foreach (var s in steps) { if (s.Width > 0) g.Stroke(s.Path, s.Color, s.Width, s.Round); else g.Fill(s.Path, s.Color); s.Path.Dispose(); }
            g.Restore(plain);
            ToFeet();
            Extras(g, b.Pose, b.PoseTime, new(at[0], -at[1]), b.FacingRight ? 1 : -1, b.Effort);
        }
        finally { pin.Free(); }
        var picture = new Picture(pixels, frame);
        if (name != "")
        {
            if ((cached += pixels.Length * 4) > 80 << 20) { drawn.Clear(); cached = pixels.Length * 4; } // a run in all 16 directions fits
            drawn[key] = picture;
        }
        return picture;
    }

    readonly record struct Step(GraphicsPath Path, Color Color, float Width, bool Round);

    List<Step> Replay(int n)
    {
        List<Step> steps = []; List<PointF> points = []; List<byte> kinds = []; PointF start = default; var open = false;
        PointF At(int k) => new((float)op[k], (float)op[k + 1]);
        void Begin(PointF p) { if (kinds.Count > 0 && kinds[^1] == 0) { points.RemoveAt(points.Count - 1); kinds.RemoveAt(kinds.Count - 1); } points.Add(p); kinds.Add(0); start = p; open = true; }
        void Add(PointF p, byte kind) { points.Add(p); kinds.Add(kind); }
        // A canvas keeps its path after painting, and later steps may add to it, hence the copy.
        GraphicsPath? Copy()
        {
            var m = kinds.Count; if (m > 0 && kinds[^1] == 0) m--; // a lone point draws nothing, and Windows rejects it
            return m == 0 ? null : new GraphicsPath([.. points.Take(m)], [.. kinds.Take(m)], FillMode.Winding);
        }
        Color Paint(int k) => Color.FromArgb((int)Math.Round(255 * op[k + 3]), (int)Math.Round(255 * op[k]), (int)Math.Round(255 * op[k + 1]), (int)Math.Round(255 * op[k + 2]));
        for (var i = 0; i < n;)
        {
            var code = (int)op[i];
            if (code is 2 or 3 or 4 && !open) Begin(points.Count > 0 ? start : At(i + 1)); // after a close, the next line leaves from where that figure began
            switch (code)
            {
                case 0: points.Clear(); kinds.Clear(); open = false; i++; break;
                case 1: Begin(At(i + 1)); i += 3; break;
                case 2: Add(At(i + 1), 1); i += 3; break;
                case 3:
                    PointF a = points[^1], c = At(i + 1), e = At(i + 3);
                    Add(new(a.X + (c.X - a.X) * 2 / 3, a.Y + (c.Y - a.Y) * 2 / 3), 3); Add(new(e.X + (c.X - e.X) * 2 / 3, e.Y + (c.Y - e.Y) * 2 / 3), 3); Add(e, 3); i += 5; break;
                case 4: Add(At(i + 1), 3); Add(At(i + 3), 3); Add(At(i + 5), 3); i += 7; break;
                case 5: if (open && kinds[^1] != 0) { kinds[^1] |= 0x80; open = false; } i++; break;
                case 6: if (Copy() is { } fill) steps.Add(new(fill, Paint(i + 1), 0, false)); i += 5; break;
                case 7: if (Copy() is { } line) steps.Add(new(line, Paint(i + 1), (float)op[i + 5], op[i + 6] == 1)); i += 7; break;
                default: throw new InvalidOperationException("cat.js wrote an unknown step");
            }
        }
        return steps;
    }

    /// Marks for the moods the author's clips do not have: drawExtras in Cat.swift. Same units as the cat, y up, never mirrored.
    static void Extras(Graphics g, Pose pose, double t, P head, double dir, double effort)
    {
        const double pi = Math.PI; double top = head.Y + 38; double Sin(double a) => Math.Sin(a);
        switch (pose)
        {
            case Pose.proud:
                for (var i = 0; i < 3; i++) { var u = (t + i / 3.0) % 1; g.Mark("✦", 14 * (0.7 + 0.5 * u), head.X + (i - 1) * 26, top + 18 * u, Ink.Amber, Sin(u * pi)); }
                break;
            case Pose.annoyed: g.Mark("💢", 15, head.X + 26, top - 8 + Sin(t * 14)); break;
            case Pose.startled: g.Mark("!", 26, head.X, top + 14, Ink.Amber); break;
            case Pose.phew: g.Mark("💨", 14, head.X + dir * (36 + 12 * Math.Min(t, 1)), head.Y - 8, null, 1 - t); break;
            case Pose.tug or Pose.hang or Pose.perch when Math.Abs(effort) > 0.35:
            {
                var u = t * 1.6 % 1; g.Mark("💧", 11, head.X - dir * (28 + 9 * u), head.Y + 20 + 10 * u - 16 * u * u, null, 1 - u); break;
            }
            case Pose.yarn:
            {
                // The paw lands at 0.2 s, and the ball is back in time for the next one 1.4 s later.
                double u = Math.Max(0, t % 1.4 - 0.2) / 1.2, x = 34 + 34 * Sin(u * pi), r = 9; var was = g.Save();
                g.TranslateTransform((float)(dir * x), (float)(-4 - x * 0.12));
                using var thread = new GraphicsPath(); double ex = -dir * (x - 14), ey = -r + 3, cx = -dir * x / 2, cy = -r - 5, sy = -r + 1;
                thread.AddBezier(0, (float)sy, (float)(cx * 2 / 3), (float)(sy + (cy - sy) * 2 / 3), (float)(ex + (cx - ex) * 2 / 3), (float)(ey + (cy - ey) * 2 / 3), (float)ex, (float)ey);
                g.Stroke(thread, Ink.Hex(0xC73345), 1.6);
                g.RotateTransform((float)(-dir * x / r * 180 / pi)); Toy.Ball(g, r);
                g.Restore(was); break;
            }
            case Pose.boxed or Pose.boxNap: Toy.BoxFront(g); break;
            case Pose.butterfly: // round in 2 s, as the paws do
            {
                double a = t * pi, flap = 0.35 + 0.65 * Math.Abs(Math.Cos(t * 6 * pi)); var was = g.Save();
                g.TranslateTransform((float)(dir * 12 + 24 * Sin(a)), (float)(100 + 6 * Sin(2 * a)));
                foreach (var right in new[] { false, true })
                {
                    g.Fill(Shape.Ellipse(right ? 0 : -9 * flap, -1, 9 * flap, 10), Ink.Hex(0x599EED)); g.Fill(Shape.Ellipse(right ? 0 : -6 * flap, -7, 6 * flap, 7), Ink.Hex(0xF2C24D));
                }
                g.Fill(Shape.Ellipse(-1, -6, 2, 13), Color.Black); g.Restore(was); break;
            }
            case Pose.dance:
                for (var i = 0; i < 2; i++) { double u = (t / 1.2 + i / 2.0) % 1, s = i == 0 ? 1 : -1; g.Mark(i == 0 ? "♪" : "♫", 17, s * (38 + 8 * Sin(u * 2 * pi)), 62 + 34 * u, Ink.Amber, Sin(u * pi)); }
                break;
            case Pose.love:
                for (var i = 0; i < 2; i++) { var u = (t / 1.2 + i / 2.0) % 1; g.Mark("♥", 15, (i == 0 ? 34 : -34) + 5 * Sin(u * 2 * pi), 74 + 34 * u, Ink.Hex(0xF06B80), Sin(u * pi)); }
                break;
            case Pose.speechless:
                for (var i = 0; i < (int)(t / 2.4 % 1 * 4); i++) g.Fill(Shape.Ellipse(34 + i * 9, 96, 5, 5), Ink.Hex(0x595959));
                break;
            case Pose.melt:
                for (var i = 0; i < 3; i++) { double u = (t / 2.4 + i / 3.0) % 1, r = 3 + 3 * u; g.Stroke(Shape.Circle(head.X + (i - 1) * 15, 58 + 40 * u, r), Ink.Hex(0x737373, Sin(u * pi)), 1.8); }
                break;
            case Pose.starry:
                for (var i = 0; i < 3; i++) { var u = (t / 1.6 + i / 3.0) % 1; g.Mark("✦", 9 + 6 * Sin(u * pi), new[] { -40, 38, 26 }[i], new[] { 72, 84, 104 }[i], Ink.Amber, Sin(u * pi)); }
                break;
            case Pose.ponder: g.Mark("?", 20, dir * -30, 96 + 3 * Sin(t * 2 * pi / 3), Ink.Hex(0x595959)); break;
            case Pose.sulk: g.Mark("💢", 13 + 1.5 * Sin(t * 4 * pi / 3.2), dir * 24, 88); break;
            case Pose.shock:
                foreach (var a in new[] { -0.45, 0, 0.45 })
                {
                    double x = Sin(a + dir * 0.35), y = Math.Cos(a + dir * 0.35); g.Stroke(Shape.Line(head.X + x * 42, head.Y + y * 42, head.X + x * 51, head.Y + y * 51), Ink.Hex(0x595959), 2.4);
                }
                break;
            case Pose.fired: g.Mark("🔥", 16, dir * -34, 98 + 2 * Sin(t * 4 * pi)); break;
            case Pose.sneeze when t > 0.95: g.Mark("💨", 18, head.X + dir * (34 + 30 * Math.Min(t - 0.95, 0.6)), head.Y - 12, null, 1 - (t - 0.95) / 0.7); break;
        }
    }
}
