using System.Drawing.Imaging;

namespace CatCursor;

/// The checks of Brain.swift's selfTest, and a sheet with every pose to look at.
static class SelfTest
{
    static readonly R screen = new(40, 10, 1400, 800);
    static P at;
    static TextWriter o = Console.Out;

    static void Run(Brain b, double seconds, Func<double, P>? move = null, Func<double, Grab>? grab = null)
    {
        for (var i = 0; i < (int)(seconds * 60 + 1e-6); i++)
        {
            var t = i / 60.0;
            if (move != null) at = move(t);
            b.Tick(1 / 60.0, at, screen, grab?.Invoke(t));
        }
    }
    sealed class Failed(string what) : Exception(what);
    static void Check(bool ok, string what) { if (!ok) throw new Failed(what); o.WriteLine($"ok  {what}"); }
    static bool Shows(P p) => screen.Inset(-41, -5).Contains(p);
    static Brain Alone() { var b = new Brain(at) { Roams = true }; b.Enter(screen); return b; }

    public static int Run()
    {
        o = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
        try { Follows(); Helps(); ComesAndGoes(); PlaysAlone(); IsCarried(); HasToys(); Draws(); Edges(); return 0; }
        catch (Failed e) { o.WriteLine($"FAILED  {e.Message}"); return 1; }
        catch (Exception e) { o.WriteLine($"FAILED  {e}"); return 1; }
    }

    static void Follows()
    {
        at = new(600, 400); var b = new Brain(at);
        Run(b, 1); Check(b.Pose == Pose.sit, "sits when idle");
        b.Press(0); Run(b, 0.1); Check(b.Pose == Pose.leftPaw, "left click");
        Run(b, 1); Check(b.Pose == Pose.leftPaw, "paw stays out while held");
        b.Release(0); Run(b, 0.1); Check(b.Pose == Pose.sit, "paw returns");
        b.Press(1); b.Release(1); Run(b, 0.1); Check(b.Pose == Pose.rightPaw, "a quick right click is still visible");
        Run(b, 1); b.Press(2); Run(b, 0.1); Check(b.Pose == Pose.bothPaws, "middle click"); b.Release(2);
        Run(b, 1); b.Scroll(); Run(b, 0.1); Check(b.Pose == Pose.roll, "scroll");
        Run(b, 1); b.Meow(); Run(b, 0.2); Check(b.Pose == Pose.meow, "volume"); Run(b, 3);
        for (var i = 0; i < 7; i++) { b.Press(0); b.Release(0); Run(b, 0.1); }
        Check(b.Pose == Pose.annoyed, "click spam annoys it"); Run(b, 2);
        at = new(1200, 300); Run(b, 0.1); Check(b.Pose == Pose.run && b.FacingRight, "runs right");
        Run(b, 3); Check(b.Pos.To(at) < 90, "catches up");
        at = new(1439, 5); Run(b, 3); Check(screen.Inset(-1, -1).Contains(b.Pos), "stays on screen in the corner");
        at = new(600, 400); Run(b, 3);
        var seen = new HashSet<Pose>(); for (var i = 0; i < 540; i++) { Run(b, 1 / 60.0); seen.Add(b.Pose); }
        Check(seen.Intersect(Brain.Acts).Count() == 2, "fidgets twice while waiting");
        Run(b, 2); Check(b.Pose == Pose.lie, "lies down"); at = at with { X = at.X + 400 }; Run(b, 0.1); Check(b.Pose == Pose.startled, "a sudden jump startles it"); Run(b, 3);
        Run(b, 21.5); Check(b.Pose == Pose.yawn, "yawns"); Run(b, 5); Check(b.Pose == Pose.sleep, "sleeps");
        at = at with { X = at.X + 5 }; Run(b, 0.1); Check(b.Pose == Pose.stretch, "stretches on waking"); Run(b, 2);
        at = new(600, 400); Run(b, 3);
        Run(b, 1.2, t => new(600 + 60 * Math.Sin(t * 20), 400)); Check(b.Pose == Pose.purr, "gentle shake"); Run(b, 4);
        Run(b, 0.9, t => new(600 + 250 * Math.Sin(t * 25), 400)); Check(b.Pose == Pose.dizzy, "hard shake");
        Run(b, 9.2); Check(b.Pose == Pose.sit, "recovers");
    }

    // Window edges. The paws must stay on the edge once it has a grip.
    static void Helps()
    {
        static Func<double, Grab> Side(double x, double v, double o) => t => new Grab.Edge(new(x + v * t, 400), o);
        at = new(600, 400); var b = new Brain(at); Run(b, 1);
        b.Press(0);
        Run(b, 1.5, null, Side(620, 200, 1)); Check(b.Pose == Pose.tug && !b.FacingRight && b.Effort < -0.5, "hauls the right edge outwards");
        Check(Math.Abs(b.Pos.X - Brain.SideGrip.X * Brain.Scale - (620 + 200 * 89 / 60.0)) < 0.5, "paws are on the edge");
        Run(b, 1, null, Side(917, -200, 1)); Check(b.Effort > 0.5, "shoves it back in");
        Run(b, 1, null, Side(717, 0, 1)); Check(Math.Abs(b.Effort) < 0.05, "rests while the edge rests");
        b.Release(0); Run(b, 0.2); Check(b.Pose == Pose.phew, "worn out after resizing"); Run(b, 2);
        Run(b, 1, null, Side(1439, 0, 1)); Check(b.Pose == Pose.tug && b.FacingRight, "works from inside at the screen edge"); Run(b, 3);
        Run(b, 1, null, _ => new Grab.Bottom(new(600, 300))); Check(b.Pose == Pose.hang, "hangs from a bottom edge");
        Run(b, 1, null, _ => new Grab.Bottom(new(600, 20))); Check(b.Pose == Pose.perch, "stands on it when there is no room below");
        Run(b, 1, null, _ => new Grab.Top(new(600, 500))); Check(b.Pose == Pose.perch, "stands on a top edge"); Run(b, 3);
        Run(b, 1, null, _ => new Grab.File()); Check(b.Pose == Pose.carry, "carries a file"); Run(b, 0.2); Check(b.Pose == Pose.proud, "proud of the delivery");
    }

    static void ComesAndGoes()
    {
        Brain b = new(at);
        foreach (var side in Enum.GetValues<Side>())
        {
            b = new Brain(at) { Gates = [side] }; b.Enter(screen);
            Check(!Shows(b.Pos), $"starts out of sight, {side}");
            Run(b, 0.3); Check(b.Pose == Pose.jump, $"leaps in, {side}");
            Run(b, 3); Check(b.Pose == Pose.sit && b.Pos.To(at) < 40, $"then joins the pointer, {side}");
            b.Leave(); Run(b, 1.8); Check(b.Gone && !Shows(b.Pos), $"is gone within two seconds, {side}");
        }
        b.Stay(); Run(b, 2); Check(!b.Gone && b.Pose == Pose.sit, "comes back when called while leaving");
        R left = new(0, 0, 1440, 900), right = new(1440, 100, 1920, 1080);
        Check(Brain.GatesOf(left, [left, right]).SequenceEqual([Side.left, Side.bottom, Side.top]), "does not leap onto the next screen");
    }

    static void PlaysAlone()
    {
        var b = Alone(); Run(b, 1);
        var games = new HashSet<Game>(); int rest = 0, away = 0, ticks = 0; var strayed = false;
        for (var i = 0; i < 60 * 60 * 20; i++) // an hour, with the pointer rushing about
        {
            at = new(Rand.In(40, 1440), Rand.In(10, 810)); b.Tick(1 / 20.0, at, screen, new Grab.File());
            ticks++; if (b.Playing is { } g) games.Add(g);
            if (b.Speed == 0) rest++;
            if (!Shows(b.Pos)) { away++; strayed |= b.Playing is not (Game.trip or Game.peek); }
        }
        Check(games.Count == Enum.GetValues<Game>().Length - Enum.GetValues<ToyKind>().Length, "plays every game that needs no toy");
        Check(!strayed && away > 0, "only leaves the screen on a trip");
        Check(rest * 3 > ticks * 2, $"rests more than it moves ({rest * 100 / ticks}%)");
        while (b.Speed > 0 || !Shows(b.Pos) || b.Pose == Pose.jump) Run(b, 0.1);
        b.Press(0); b.Release(0); Run(b, 0.05); Check(b.Pose is not (Pose.purr or Pose.leftPaw), "ignores clicks elsewhere");
        while (b.Airborne) Run(b, 0.1); // it purrs only once it has landed
        b.Pick(); b.PutDown(); Run(b, 0.05); Check(b.Pose == Pose.purr, "purrs when clicked"); Run(b, 3);
    }

    static void IsCarried()
    {
        var b = Alone(); Run(b, 1);
        while (!Shows(b.Pos)) Run(b, 0.1);
        at = b.Pos; Run(b, 0.02); b.Pick(); Run(b, 0.5, _ => new(900, 500));
        Check(b.Pose == Pose.scruff && Math.Abs(b.Pos.X - 900) < 1, "dangles from the pointer");
        var put = b.Pos; b.PutDown(); Run(b, 1); Check(b.Pose == Pose.look && b.Pos == put, "stays where it is put");
        var close = 0; for (var i = 0; i < 20 * 60 * 20; i++) { b.Tick(1 / 20.0, at, screen); if (b.Pos.To(put) < 420) close++; }
        Check(close > 20 * 60 * 15, $"stays around there ({close / 240}% of the time)");
        Run(b, 0.02); b.Pick(); Run(b, 0.5, _ => new(5, 0)); b.PutDown(); Run(b, 1); Check(Shows(b.Pos), "is put back inside the screen");
    }

    static void HasToys()
    {
        var ball = new Toy(ToyKind.yarn, new(700, 400)); double way = 0; var inside = true;
        ball.Hold(new(700, 400));
        for (var i = 1; i <= 10; i++) ball.Tick(1 / 60.0, new(700 + 25 * i, 400), screen);
        ball.Release();
        for (var i = 0; i < 600; i++) { var x = ball.Pos.X; ball.Tick(1 / 60.0, default, screen); way += Math.Abs(ball.Pos.X - x); inside &= screen.Inset(-1, -1).Contains(ball.Pos); }
        Check(way > 500 && !ball.Moving && inside, "a thrown ball rolls, bounces and stops");
        Brain b;
        foreach (var kind in Enum.GetValues<ToyKind>())
        {
            b = Alone(); Run(b, 0.3); at = new(700, 400); // on its way in, or it might just be leaving on a trip
            Run(b, 0.02); b.Add(kind, true); var seen = new HashSet<Pose>(); var hit = false;
            for (var i = 0; i < 60 * 14; i++) { b.Tick(1 / 60.0, at, screen); seen.Add(b.Pose); hit |= b.Toys[0].Vel != default || b.Toys[0].Angle != 0; }
            var want = kind switch { ToyKind.yarn => Pose.run, ToyKind.mouse => Pose.bothPaws, ToyKind.feather => Pose.reach, ToyKind.box => Pose.boxed, _ => Pose.eat };
            Check(seen.Contains(want) && (hit || kind is ToyKind.box or ToyKind.bowl), $"plays with the {kind}");
        }
        b = Alone(); Run(b, 0.3); b.Add(ToyKind.box, true);
        for (var i = 0; i < 600 && b.Pose != Pose.boxed; i++) Run(b, 1 / 60.0);
        Check(b.Pose == Pose.boxed && b.Pos == b.Toys[0].Pos, "sits in the box"); b.Toys = []; Run(b, 0.1); Check(b.Pose != Pose.boxed, "gets up when the box is taken away");
        b = Alone(); Run(b, 0.3); b.Add(ToyKind.bowl, true); Run(b, 8); Check(b.Pose is Pose.eat or Pose.groom, "notices a toy even in mid-leap");
        b = Alone(); Run(b, 1); b.Add(ToyKind.feather, false); b.Pick(); b.PutDown(); var hops = 0;
        for (var i = 0; i < 60 * 60; i++) { at = new(700 + 250 * Math.Sin(i / 12.0), 450); b.Tick(1 / 60.0, at, screen); if (b.Pose == Pose.reach) hops++; }
        Check(hops > 60, "leaps at a waved feather"); at = new(700, 400);
        b = Alone(); Run(b, 0.3); foreach (var k in Enum.GetValues<ToyKind>()) b.Add(k, false);
        var games = new HashSet<Game>(); var every = Enum.GetValues<Game>().Where(g => g != Game.yarn).ToHashSet(); // its own ball stays away when there is a real one
        for (var i = 0; i < 60 * 60 * 20 * 10 && !every.IsSubsetOf(games); i++) { b.Tick(1 / 20.0, at, screen); if (b.Playing is { } g) games.Add(g); }
        Check(games.SetEquals(every), $"plays with every toy and still plays alone (missing {string.Join(", ", every.Except(games))})");
        b.Roams = false; at = new(600, 400); Run(b, 5); Check(b.Pos.To(at) < 40, "follows again");
    }

    static void Draws()
    {
        using var cat = new Cat(); at = new(600, 400); var b = new Brain(at); Run(b, 1);
        List<Cat.Picture> Loop() => [.. Enumerable.Range(0, 80).Select(_ => cat.Draw(0.05, b, 2))];
        for (var i = 0; i < 20; i++) cat.Draw(0.05, b, 2); // settle into the pose
        HashSet<Cat.Picture> first = new(Loop(), ReferenceEqualityComparer.Instance), second = new(Loop(), ReferenceEqualityComparer.Instance);
        Check(first.Count == 40 && first.SetEquals(second), "a sitting cat reuses its pictures");
        var drawn = new HashSet<Cat.Picture>(ReferenceEqualityComparer.Instance); var empty = "";
        foreach (var p in Enum.GetValues<Pose>())
        {
            b.Pretend(p); var picture = cat.Draw(0.05, b, 1);
            for (var i = 0; i < 12; i++) picture = cat.Draw(0.05, b, 1);
            if (picture.Frame.Width <= 40 || picture.Frame.Height <= 40 || picture.Pixels.Count(c => (uint)c >> 24 > 128) < 800) empty += $" {p}";
            drawn.Add(picture);
        }
        Check(drawn.Count == Enum.GetValues<Pose>().Length && empty == "", $"draws every pose, each with its own pictures{empty}");
        var sound = Meow.Sound(); Check(sound.Length > 60000, "makes its meow");
    }

    static void Edges()
    {
        R w = new(100, 100, 400, 300); WindowEdge? Edge(R to, double x, double y) => DragWatcher.EdgeOf(w, to, new(x, y));
        Check(Edge(new(150, 100, 400, 300), 300, 399) == null, "a window move is not a resize");
        Check(Edge(new(100, 100, 420, 300), 501, 250) == WindowEdge.right, "finds the right edge");
        Check(Edge(new(90, 100, 410, 300), 99, 250) == WindowEdge.left, "finds the left edge");
        Check(Edge(new(100, 80, 400, 320), 300, 99) == WindowEdge.bottom, "finds the bottom edge");
        Check(Edge(new(100, 100, 400, 320), 300, 401) == WindowEdge.top, "finds the top edge");
        Check(Edge(new(100, 80, 400, 320), 499, 101) == WindowEdge.right, "a corner counts as its side");
        Check(DragWatcher.OnBorder(w, new(503, 250)) && !DragWatcher.OnBorder(w, new(300, 385)), "a title bar is not a border");
    }

    /// Every pose and toy on one picture.
    public static void Sheet(string file)
    {
        const int w = 352, h = 272, columns = 8; const double k = 1.6;
        var poses = Enum.GetValues<Pose>(); var toys = Enum.GetValues<ToyKind>(); var cells = poses.Length * 2 + toys.Length;
        using var sheet = new Bitmap(w * columns, h * ((cells + columns - 1) / columns)); using var g = Graphics.FromImage(sheet); using var font = new Font("Segoe UI", 12);
        g.Clear(Color.FromArgb(203, 217, 224));
        for (var i = 0; i < cells; i++)
        {
            int x = i % columns * w, y = i / columns * h;
            if (i < poses.Length * 2)
            {
                var pose = poses[i / 2]; var right = i % 2 == 1; using var cat = new Cat(); var b = new Brain(default); Cat.Picture? p = null;
                double turn = pose is Pose.walk or Pose.run or Pose.jump or Pose.flip ? 1.35 : pose is Pose.hang or Pose.carry ? 0 : pose == Pose.tug ? 1.2 : pose == Pose.scruff ? 0.5 : Math.PI / 4;
                var end = pose is Pose.startled ? 0.15 : pose == Pose.sneeze && right ? 1.15 : right ? 0.9 : 0.5;
                for (double t = -0.5; t < end; t += 1 / 30.0) { b.Pretend(pose, Math.Max(t, 0), turn * (right ? 1 : -1), right, pose is Pose.tug or Pose.hang or Pose.perch && right ? -1 : 0, pose is Pose.walk ? 90 : pose is Pose.run ? 700 : 0, right ? 0.6 : 0); p = cat.Draw(1 / 30.0, b, k); }
                unsafe { fixed (int* px = p!.Pixels) { using var image = new Bitmap(p.Frame.Width, p.Frame.Height, p.Frame.Width * 4, PixelFormat.Format32bppPArgb, (nint)px); g.DrawImage(image, x + p.Frame.X, y + p.Frame.Y, p.Frame.Width, p.Frame.Height); } }
                g.DrawString($"{pose}{(right ? " R" : "")}", font, Brushes.Black, x + 6, y + h - 26);
            }
            else
            {
                var kind = toys[i - poses.Length * 2]; var was = g.Save(); g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TranslateTransform(x + w / 2, y + (kind == ToyKind.feather ? 50 : 170)); g.ScaleTransform(2, -2); Toy.Draw(g, kind, 0.2); g.Restore(was);
                g.DrawString(kind.ToString(), font, Brushes.Black, x + 6, y + h - 26);
            }
        }
        sheet.Save(file, ImageFormat.Png);
    }
}
