namespace CatCursor;

/// The names are those cat.js knows.
enum Pose
{
    walk, run, sit, look, groom, scratch, lie, yawn, sleep, stretch,
    leftPaw, rightPaw, bothPaws, roll, meow, purr, dizzy, annoyed, startled,
    tug, hang, perch, phew, carry, proud,
    jump, stalk, tail, yarn,
    butterfly, flip, dance, sharpen, sneeze, slip, belly, meerkat, beg,
    scruff, reach, boxed, boxNap, eat, ponder,
    joy, cry, starry, love, shock, speechless, melt, fired, shy, sulk
}

enum Side { left, right, bottom, top }

enum Game
{
    stroll, zoomies, hunt, tail, yarn, groom, scratch, stretch, loaf, nap, trip,
    butterfly, flip, dance, sharpen, sneeze, slip, peek, belly, meerkat, beg, ponder,
    toyYarn, toyMouse, toyFeather, toyBox, toyBowl
}

/// What the pointer is dragging.
abstract record Grab
{
    public sealed record Edge(P At, double Outward) : Grab; // left or right window edge; outward is -1 or +1
    public sealed record Bottom(P At) : Grab;
    public sealed record Top(P At) : Grab;
    public sealed record File : Grab;
}

abstract record Act
{
    public sealed record Go(P Goal, double Speed) : Act;
    public sealed record Leap(P? From, P To, double Height, double Time, Pose Pose = Pose.jump) : Act;
    public sealed record Hold(Pose Pose, double Time) : Act;
    public sealed record Chase(ToyKind Kind, double Time) : Act; // until it is there, or for so many seconds
    public sealed record Pounce(ToyKind Kind) : Act;
    public sealed record Strike(ToyKind Kind, Pose Pose) : Act;
}

/// Decides where the cat is and what it does: Brain.swift, line by line. Change both together.
/// It never touches the screen, so `--selftest` can drive it with a fake clock.
sealed class Brain
{
    public const double Scale = 0.8;

    public P Pos { get; private set; }
    public Pose Pose { get; private set; } = Pose.sit;
    public bool FacingRight { get; private set; } = true;
    /// Seconds since the current pose began.
    public double PoseTime { get; private set; }
    /// Which way it looks: 0 at the viewer, positive to the right, in radians.
    public double Heading { get; private set; } = -Math.PI / 4;
    /// Ground speed in points per second.
    public double Speed { get; private set; }
    /// How hard it works a window edge: -1 hauls backwards, +1 shoves forwards, 0 just holds on.
    public double Effort { get; private set; }
    /// Sideways swing while it hangs or carries, -1...1.
    public double Sway { get; private set; }

    double now;
    P cursor;
    double side = 1; // +1: the cat sits to the right of the pointer
    double lastActive; int idleActs; bool wasIdle, moving;

    readonly HashSet<int> held = [];
    (int Button, double Until) tapped = (0, -1);
    List<double> taps = [];
    double scrollUntil = -1;
    (Pose Pose, double Until)? forced;

    Grab? grab; bool gripped; double worked; P? edge;

    bool roams;
    /// Set: it plays on its own and takes no notice of the pointer.
    public bool Roams
    {
        get => roams;
        set { roams = value; script = []; held.Clear(); lastActive = now; home = null; Toys = []; pressed = null; Lifted = false; }
    }
    /// Sides of the screen it may come and go by.
    public Side[] Gates = Enum.GetValues<Side>();
    public bool Leaving { get; private set; }
    List<Act> script = []; double elapsed; P leapFrom;
    public Game? Playing { get; private set; }
    R room;
    public List<Toy> Toys = [];
    /// Where the user put it down. It stays around there.
    P? home;
    P? pressed;
    public bool Lifted { get; private set; }
    /// From the feet to the scruff the user holds it by.
    public const double ScruffGrip = 62;

    double strokeDir, strokeLen, strokeStart;
    readonly List<(double Time, double Speed)> strokes = [];

    /// From the pointer to the feet. A paw strike reaches 40 units at 45 degrees, so it lands on the pointer.
    public static readonly P Gap = new(22, 9), SideGrip = new(30, 36);
    public const double HangGrip = 84, PerchGrip = 26;
    public static readonly Pose[] Acts = [Pose.look, Pose.joy, Pose.groom, Pose.starry, Pose.ponder, Pose.scratch, Pose.shy, Pose.speechless, Pose.sulk, Pose.fired, Pose.love, Pose.melt, Pose.cry];
    const double LieAfter = 10, YawnAfter = 24, SleepAfter = 25.5;

    public Brain(P cursor) { this.cursor = cursor; Pos = new(cursor.X + Gap.X, cursor.Y + Gap.Y); }

    static double Clamp(double v, double a, double b) => Math.Min(Math.Max(v, a), b); // never throws, unlike Math.Clamp

    public void Press(int button)
    {
        if (roams) return;
        held.Add(button); tapped = (button, now + 0.3);
        taps = [.. taps.Where(t => now - t < 2), now];
        Touch();
        if (taps.Count >= 7) { taps = []; Force(Pose.annoyed, 1.8); }
    }
    public void Release(int button) => held.Remove(button);
    public void Scroll() { if (roams) return; scrollUntil = now + 0.35; Touch(); }
    public void Meow() => Force(Pose.meow, 1.1);

    void Force(Pose p, double d)
    {
        if (forced?.Pose == Pose.dizzy && p != Pose.dizzy) return;
        forced = (p, now + d); Touch();
    }
    void Touch()
    {
        if (Pose == Pose.sleep && forced == null) forced = (Pose.stretch, now + 1.3);
        lastActive = now;
    }

    /// `bounds` is where the cat's feet may be on the pointer's screen.
    public void Tick(double dt, P next, R bounds, Grab? newGrab = null)
    {
        now += dt; PoseTime += dt; room = bounds;
        P d = new(next.X - cursor.X, next.Y - cursor.Y); var jump = cursor.To(next);
        void Swing() => Sway += (Clamp(-d.X / Math.Max(dt, 0.001) / 900, -1, 1) - Sway) * Math.Min(1, dt * 10);
        void Expire() { if (forced is { } f && now >= f.Until) forced = null; }
        if (Leaving || roams || script.Count > 0)
        {
            cursor = next; lastActive = now;
            Expire();
            grab = null; gripped = false; worked = 0; edge = null;
            Swing();
            foreach (var t in Toys) t.Tick(dt, next, bounds);
            if (pressed == null) Play(dt); else Dangle();
            return;
        }
        if (jump > 0.5)
        {
            if (jump / Math.Max(dt, 0.001) > 2500 && Pose is (Pose.lie or Pose.look or Pose.groom or Pose.scratch)) forced = (Pose.startled, now + 0.35);
            Touch();
        }
        cursor = next;
        Swing();
        Expire();

        if (newGrab == null && grab != null)
        {
            // Let go: proud of a delivered file, worn out after real work on a window.
            if (grab is Grab.File) Force(Pose.proud, 1.4); else if (worked > 0.4) Force(Pose.phew, 1.1);
            Pos = Pos with { Y = Clamp(Pos.Y, bounds.MinY, bounds.MaxY) };
        }
        if ((grab == null) != (newGrab == null)) { gripped = false; worked = 0; edge = null; Effort = 0; }
        grab = newGrab;
        if (newGrab != null) Work(newGrab, dt, bounds);
        else { TrackShake(d.X); Follow(dt, bounds); }
    }

    void Set(Pose next) { if (next != Pose) { Pose = next; PoseTime = 0; } }
    /// For the tests and the picture sheets.
    public void Pretend(Pose p, double? time = null, double? heading = null, bool? right = null, double effort = 0, double speed = 0, double sway = 0)
    {
        Set(p); PoseTime = time ?? PoseTime; Heading = heading ?? Heading; FacingRight = right ?? FacingRight; Effort = effort; Speed = speed; Sway = sway;
    }

    // ---- acting out a script

    /// Where the feet may be on a screen, so that the whole cat stays visible.
    public static R Room(R screen) => new(screen.MinX + 42, screen.MinY + 6, screen.W - 84, screen.H - 90);

    /// The sides with no other screen behind them, or a leap out would land on that one.
    public static Side[] GatesOf(R home, IReadOnlyList<R> screens)
    {
        var open = Enum.GetValues<Side>().Where(side =>
        {
            var beyond = side switch
            {
                Side.left => new R(home.MinX - 200, home.MinY, 199, home.H),
                Side.right => new R(home.MaxX + 1, home.MinY, 199, home.H),
                Side.bottom => new R(home.MinX, home.MinY - 200, home.W, 199),
                _ => new R(home.MinX, home.MaxY + 1, home.W, 199)
            };
            return !screens.Any(s => s.Intersects(beyond));
        }).ToArray();
        return open.Length == 0 ? Enum.GetValues<Side>() : open;
    }

    /// Leaps in from a side, near the pointer when it is going to follow it.
    public void Enter(R bounds)
    {
        room = bounds; Leaving = false; forced = null; elapsed = 0;
        var a = Arrival(Rand.Of(Gates), roams ? Spot() : cursor);
        script = [a]; Pos = a.From!.Value;
    }
    /// Runs to the nearest side and leaps out. It is `Gone` when that is done.
    public void Leave()
    {
        Leaving = true; forced = null; elapsed = 0; pressed = null; Lifted = false;
        var near = Gates.MinBy(g => Rim(g).To(Pos));
        script = room.Inset(-60, -60).Contains(Pos) ? Departure(near) : [];
    }
    public void Stay() { Leaving = false; script = []; lastActive = now; }
    public bool Gone => Leaving && script.Count == 0;

    /// The user takes hold of the cat, and lets go of it. A press without a move is a stroke.
    public void Pick() { if (roams && !Leaving) pressed = cursor; }
    public void PutDown()
    {
        if (pressed == null) return;
        pressed = null;
        if (!Lifted) { Force(Pose.purr, 2.6); return; }
        Lifted = false; home = Inside(Pos); elapsed = 0;
        script = [new Act.Leap(null, Inside(Pos), 14, 0.25), new Act.Hold(Pose.shock, 0.6), new Act.Hold(Pose.look, 2.4)];
    }
    void Dangle()
    {
        Speed = 0; Effort = 0;
        if (!Lifted && pressed!.Value.To(cursor) > 6) { Lifted = true; script = []; forced = null; Playing = null; }
        if (!Lifted) return;
        Pos = new(cursor.X, cursor.Y - ScruffGrip * Scale);
        Heading = FacingRight ? 0.5 : -0.5;
        Set(Pose.scruff);
    }

    /// Puts out a toy, for the cat to notice when the user did it just now.
    public void Add(ToyKind kind, bool notice)
    {
        var c = notice ? Pos : new P(room.MidX, room.MidY);
        Toys.Add(new Toy(kind, Inside(new(c.X + Rand.In(120, 260) * (c.X < room.MidX ? 1 : -1), c.Y + Rand.In(-120, 120)))));
        if (notice) Notice(kind);
    }
    public void Notice(ToyKind kind)
    {
        if (!roams || Leaving || pressed != null) return;
        if (script.Count > 0 && script[0] is Act.Leap leap && Inside(leap.To) == leap.To) script = [leap, .. ActsOf(Toy.GameOf(kind))]; // lands first
        else if (!Airborne && Inside(Pos) == Pos) { elapsed = 0; script = ActsOf(Toy.GameOf(kind)); }
        else return;
        forced = null; Playing = Toy.GameOf(kind);
    }
    public bool Airborne => script.Count > 0 && script[0] is Act.Leap;
    Toy? Find(ToyKind k) => Toys.Find(t => t.Kind == k);
    /// Where to stand to reach a toy.
    P Beside(Toy t)
    {
        double s = Pos.X < t.Pos.X ? -1 : 1;
        return t.Kind switch
        {
            ToyKind.box => t.Pos,
            ToyKind.feather => Inside(new(t.Pos.X + s * 10, t.Pos.Y - 70)),
            _ => Inside(new(t.Pos.X + s * Gap.X, t.Pos.Y + Gap.Y))
        };
    }

    P Spot() => new(Rand.In(room.MinX, room.MaxX), Rand.In(room.MinY, room.MaxY));
    P Inside(P p) => new(Clamp(p.X, room.MinX, room.MaxX), Clamp(p.Y, room.MinY, room.MaxY));
    /// The last place to stand before a side, and the place beyond it where nothing of the cat shows.
    P Rim(Side s)
    {
        var p = Inside(Pos);
        return s switch { Side.left => new(room.MinX, p.Y), Side.right => new(room.MaxX, p.Y), Side.bottom => new(p.X, room.MinY), _ => new(p.X, room.MaxY) };
    }
    P Outside(Side s, P p) => s switch
    {
        Side.left => new(room.MinX - 155, p.Y), Side.right => new(room.MaxX + 155, p.Y), Side.bottom => new(p.X, room.MinY - 140), _ => new(p.X, room.MaxY + 130)
    };

    Act.Leap Arrival(Side s, P near)
    {
        var land = Inside(near);
        land = s switch
        {
            Side.left => land with { X = room.MinX + 110 },
            Side.right => land with { X = room.MaxX - 110 },
            Side.bottom => land with { Y = room.MinY + 50 },
            _ => land with { Y = Math.Min(land.Y, room.MaxY - 150) }
        };
        var from = Outside(s, land);
        // A quarter of the drop as height makes it start level and fall freely.
        return new(from, land, s == Side.top ? (from.Y - land.Y) / 4 : 90, s == Side.top ? 0.75 : 0.65);
    }
    List<Act> Departure(Side s)
    {
        var rim = Rim(s);
        return [new Act.Go(rim, Math.Max(rim.To(Pos) / 0.9, 600)), new Act.Hold(Pose.stalk, 0.25), new Act.Leap(null, Outside(s, rim), s == Side.top ? 25 : 55, 0.5)];
    }

    List<Act> NextGame()
    {
        if (Inside(Pos) != Pos) return [new Act.Go(Inside(Pos), 600)]; // not `Contains`, which leaves out the far edges
        var toys = Toys.Select(t => Toy.GameOf(t.Kind)).Where(g => g != Playing).ToList();
        var alone = Enum.GetValues<Game>().Where(g => g != Playing && g switch
        {
            Game.toyYarn or Game.toyMouse or Game.toyFeather or Game.toyBox or Game.toyBowl => false,
            Game.yarn => Find(ToyKind.yarn) == null,
            Game.peek => Gates.Contains(Side.left) || Gates.Contains(Side.right),
            _ => true
        }).ToList();
        Playing = Rand.Of(toys.Count == 0 || Rand.Coin() ? alone : toys);
        List<Act> back = [];
        if (home is { } h && h.To(Pos) is var far && far > 320) back = [new Act.Go(Near(120), far > 600 ? 500 : 90)];
        return [.. back, .. ActsOf(Playing.Value)];
    }

    P Near(double r)
    {
        var c = home ?? Pos; if (home != null) r = Math.Min(r, 280);
        return Inside(new(c.X + Rand.In(-r, r), c.Y + Rand.In(-r, r) / 2));
    }

    List<Act> ActsOf(Game game)
    {
        double mid = Pos.X < room.MidX ? 1 : -1;
        P On(double dx) => Inside(new(Pos.X + dx * mid, Pos.Y)); // towards the middle, where there is room
        static Act Hold(Pose p, double t) => new Act.Hold(p, t);
        static Act Go(P p, double v) => new Act.Go(p, v);
        static Act Chase(ToyKind k, double t) => new Act.Chase(k, t);
        List<Act> acts;
        switch (game)
        {
            case Game.stroll: acts = [Go(Near(450), 90), Hold(Pose.look, 2.4), Go(Near(300), 90)]; break;
            case Game.zoomies: acts = [Go(Spot(), 900), Go(Spot(), 900), Go(Spot(), 900), Go(Spot(), 900), Hold(Pose.phew, 1.1)]; break;
            case Game.hunt:
                acts = [Go(On(60), 60), Hold(Pose.stalk, 1.8), new Act.Leap(null, On(230), Math.Min(60, room.MaxY - Pos.Y), 0.5), Hold(Pose.bothPaws, 0.6), Hold(Pose.proud, 1.4)]; break;
            case Game.tail: acts = [Hold(Pose.tail, 2.6), Hold(Pose.dizzy, 3.6)]; break;
            case Game.yarn: acts = [Hold(Pose.yarn, 7)]; break;
            case Game.groom: acts = [Hold(Pose.groom, 4)]; break;
            case Game.scratch: acts = [Hold(Pose.scratch, 2)]; break;
            case Game.stretch: acts = [Hold(Pose.stretch, 1.3)]; break;
            case Game.loaf: acts = [Hold(Pose.lie, Rand.In(8, 16))]; break;
            case Game.nap: acts = [Hold(Pose.lie, 3), Hold(Pose.yawn, 1.4), Hold(Pose.sleep, Rand.In(20, 40)), Hold(Pose.stretch, 1.3)]; break;
            case Game.trip:
            {
                var away = Rand.Of(Gates); var others = Gates.Where(g => g != away).ToList();
                acts = [.. Departure(away), Hold(Pose.sit, Rand.In(3, 8)), Arrival(others.Count == 0 ? away : Rand.Of(others), Spot())]; break;
            }
            case Game.butterfly: acts = [Hold(Pose.butterfly, 4), Go(On(80), 90), Hold(Pose.butterfly, 4)]; break;
            case Game.flip: acts = [new Act.Leap(null, On(100), Math.Min(70, room.MaxY - Pos.Y), 0.7, Pose.flip), Hold(Pose.proud, 1.4)]; break;
            case Game.dance: acts = [Hold(Pose.dance, 5)]; break;
            case Game.sharpen: acts = [Hold(Pose.sharpen, 4)]; break;
            case Game.sneeze: acts = [Hold(Pose.sneeze, 1.8), Hold(Pose.annoyed, 0.8)]; break;
            case Game.slip: acts = [Go(On(260), 700), new Act.Leap(null, On(390), 0, 0.55, Pose.slip), Hold(Pose.slip, 0.9), Hold(Pose.cry, 2.4)]; break;
            case Game.peek:
            {
                var by = Rand.Of(Gates.Where(g => g is Side.left or Side.right).ToList()); P rim = Rim(by), hidden = Outside(by, rim);
                P half = new(rim.X + (by == Side.left ? -34 : 34), rim.Y);
                acts = [.. Departure(by), Hold(Pose.sit, 1), Go(half, 110), Hold(Pose.look, 2.4), Go(hidden, 500), Hold(Pose.sit, 1), Arrival(by, Pos)]; break;
            }
            case Game.belly: acts = [Hold(Pose.belly, Rand.In(6, 12))]; break;
            case Game.meerkat: acts = [Hold(Pose.meerkat, 4)]; break;
            case Game.beg: acts = [Hold(Pose.beg, 4)]; break;
            case Game.ponder: acts = [Hold(Pose.ponder, 6)]; break;
            case Game.toyYarn:
                acts = [];
                for (var i = 0; i < 4; i++) acts.AddRange([Chase(ToyKind.yarn, 3), new Act.Strike(ToyKind.yarn, Rand.Coin() ? Pose.leftPaw : Pose.rightPaw)]);
                acts.Add(Hold(Pose.proud, 1.4)); break;
            case Game.toyMouse:
                acts = [Chase(ToyKind.mouse, 3), Hold(Pose.stalk, 0.9), Chase(ToyKind.mouse, 0.5), new Act.Pounce(ToyKind.mouse), new Act.Strike(ToyKind.mouse, Pose.bothPaws), Hold(Pose.joy, 2)]; break;
            case Game.toyFeather:
                acts = [];
                for (var i = 0; i < 3; i++) acts.AddRange([Chase(ToyKind.feather, 2), new Act.Pounce(ToyKind.feather), new Act.Strike(ToyKind.feather, Pose.reach)]);
                break;
            case Game.toyBox:
                var box = Find(ToyKind.box)!.Pos;
                acts = [Chase(ToyKind.box, 6), new Act.Pounce(ToyKind.box), Hold(Pose.boxed, 9)];
                if (Rand.Coin()) acts.Add(Hold(Pose.boxNap, 14));
                acts.Add(new Act.Leap(null, Inside(new(box.X + (box.X < room.MidX ? 110 : -110), box.Y)), 45, 0.45)); break;
            default: acts = [Chase(ToyKind.bowl, 6), Hold(Pose.starry, 1.2), Hold(Pose.eat, 5), Hold(Pose.groom, 2.9), Hold(Pose.love, 2.4)]; break;
        }
        // Between games it often shows how it feels.
        Pose[] feelings = [Pose.joy, Pose.starry, Pose.love, Pose.speechless, Pose.melt, Pose.fired, Pose.shy, Pose.sulk, Pose.cry];
        if (Rand.Coin()) acts.Add(Hold(Rand.Of(feelings), 3));
        acts.Add(Hold(Pose.sit, Rand.In(2, 6)));
        return acts;
    }

    void Play(double dt)
    {
        Speed = 0; Effort = 0;
        if (script.Count == 0) { if (Leaving) return; script = NextGame(); elapsed = 0; }
        if (forced is { } f && !Leaving && !Airborne) { Set(f.Pose); return; }
        // A waved feather gets it up from any rest.
        if (!Leaving && script[0] is Act.Hold { Pose: Pose.sit } && elapsed > 1 && Find(ToyKind.feather) is { Waved: > 400 }) Notice(ToyKind.feather);
        ToyKind? needs = script[0] switch
        {
            Act.Chase c => c.Kind, Act.Pounce p => p.Kind, Act.Strike s => s.Kind,
            Act.Hold { Pose: Pose.boxed or Pose.boxNap } => ToyKind.box,
            Act.Hold { Pose: Pose.eat } => ToyKind.bowl,
            _ => null
        };
        if (needs is { } k && (Find(k) is not { } needed || k == ToyKind.box && needed.Held != null)) { script = []; return; } // taken away
        if (elapsed == 0)
        {
            leapFrom = Pos;
            if (script[0] is Act.Pounce pounce)
            {
                var to = Beside(Find(pounce.Kind)!); var far = to.To(Pos);
                script[0] = far > 350 ? new Act.Chase(pounce.Kind, 2) : new Act.Leap(null, to, Math.Min(40, Math.Max(room.MaxY - Pos.Y, 0)), 0.3 + far / 900);
            }
            if (script[0] is Act.Strike strike && Find(strike.Kind) is { } target && Beside(target).To(Pos) < 60)
            {
                FacingRight = target.Pos.X > Pos.X; target.Hit(Pos);
            }
        }
        elapsed += dt;
        bool done;
        switch (script[0])
        {
            case Act.Go go: done = Walk(go.Goal, go.Speed, dt) < 0.5; break;
            case Act.Chase chase:
            {
                var t = Find(chase.Kind)!; var to = Beside(t);
                done = Walk(to, to.To(Pos) < 160 && chase.Kind is (ToyKind.box or ToyKind.bowl) ? 130 : 520, dt) < 3 || elapsed >= chase.Time;
                if (done) FacingRight = t.Pos.X > Pos.X;
                break;
            }
            case Act.Strike s:
                Heading = FacingRight ? Math.PI / 4 : -Math.PI / 4;
                Set(s.Pose);
                done = elapsed >= 0.5; break;
            case Act.Leap leap:
            {
                P a = leap.From ?? leapFrom, to = leap.To, old = Pos; var u = Math.Min(elapsed / leap.Time, 1);
                Pos = u == 1 ? to : new(a.X + (to.X - a.X) * u, a.Y + (to.Y - a.Y) * u + 4 * leap.Height * u * (1 - u));
                Speed = Pos.To(old) / Math.Max(dt, 0.001);
                var far = Math.Abs(to.X - a.X) > 4;
                if (far) FacingRight = to.X > a.X;
                Heading = (far && leap.Pose != Pose.slip ? 1.35 : 0.8) * (FacingRight ? 1 : -1);
                Effort = Clamp((to.Y - a.Y + 4 * leap.Height * (1 - 2 * u)) / leap.Time / 600, -1, 1);
                Set(leap.Pose);
                done = u >= 1; break;
            }
            case Act.Hold hold:
                if (hold.Pose == Pose.tail) { Heading += dt * 9; Speed = 300; } else Heading = FacingRight ? Math.PI / 4 : -Math.PI / 4;
                Set(hold.Pose);
                done = elapsed >= hold.Time; break;
            default: done = true; break; // a pounce became a leap above
        }
        if (done) { script.RemoveAt(0); elapsed = 0; }
    }

    /// Takes a step and returns how far there is still to go.
    double Walk(P goal, double v, double dt)
    {
        double gx = goal.X - Pos.X, gy = goal.Y - Pos.Y;
        if (Math.Abs(gx) > 4) FacingRight = gx > 0;
        if (goal.To(Pos) > 0.5) Heading = Math.Atan2(gx, -gy * 1.5);
        Move(goal, v, dt);
        Set(v > 420 ? Pose.run : Pose.walk);
        return goal.To(Pos);
    }

    // ---- following the pointer

    void Follow(double dt, R bounds)
    {
        // Swap sides only once the pointer is clearly past the cat, or when there is no room.
        if ((Pos.X - cursor.X) * side < -20) side = -side;
        var want = cursor.X + side * Gap.X;
        if (want < bounds.MinX || want > bounds.MaxX) side = -side;
        P goal = new(Clamp(cursor.X + side * Gap.X, bounds.MinX, bounds.MaxX), Clamp(cursor.Y + Gap.Y, bounds.MinY, bounds.MaxY));
        double gx = goal.X - Pos.X, dist = goal.To(Pos);
        moving = dist > (moving ? 3 : 14);
        Speed = 0;
        if (moving && forced?.Pose is not (Pose.dizzy or Pose.stretch or Pose.startled)) Move(goal, Clamp(dist * 7, 60, 3200), dt);
        if (Speed > 0 && Math.Abs(gx) > 4) FacingRight = gx > 0; else if (!moving) FacingRight = side < 0;
        // Up and down count for more than on a flat page, or a level run would never look level.
        Heading = Speed > 0 ? Math.Atan2(gx, -(goal.Y - Pos.Y) * 1.5) : FacingRight ? Math.PI / 4 : -Math.PI / 4;
        Set(Choose());
    }

    void Move(P goal, double v, double dt)
    {
        var dist = goal.To(Pos);
        if (dist <= 0) return;
        Speed = v;
        var step = Math.Min(v * dt, dist);
        Pos = new(Pos.X + (goal.X - Pos.X) / dist * step, Pos.Y + (goal.Y - Pos.Y) / dist * step);
    }

    Pose Choose()
    {
        var idle = now - lastActive;
        if (idle < 0.1) { if (wasIdle) idleActs++; wasIdle = false; } else if (idle > 4) wasIdle = true;
        if (forced is { } f) return f.Pose;
        bool Tapped(int b) => tapped.Button == b && now < tapped.Until;
        if (held.Contains(2) || held.Contains(0) && held.Contains(1) || Tapped(2)) return Pose.bothPaws;
        if (Speed > (Pose == Pose.run ? 260 : 420)) return Pose.run; // a drag across the screen still has to look like running
        if (held.Contains(0) || Tapped(0)) return Pose.leftPaw;
        if (held.Contains(1) || Tapped(1)) return Pose.rightPaw;
        if (now < scrollUntil) return Pose.roll;
        if (Speed > 0) return Pose.walk;
        if (idle > SleepAfter) return Pose.sleep;
        if (idle > YawnAfter) return Pose.yawn;
        if (idle > LieAfter) return Pose.lie;
        if (idle is >= 3 and <= 5.2) return Acts[idleActs * 2 % Acts.Length];
        if (idle is >= 6.4 and <= 8.6) return Acts[(idleActs * 2 + 1) % Acts.Length];
        return Pose.sit;
    }

    // ---- helping with a drag

    void Work(Grab g, double dt, R bounds)
    {
        P goal; Pose next; double along = 0;
        switch (g)
        {
            case Grab.Edge(var p, var outward):
            {
                var reach = SideGrip.X * Scale;
                // Stand outside the window and haul; with no room there, stand inside and shove.
                var stand = p.X + outward * reach;
                var o = stand >= bounds.MinX - 12 && stand <= bounds.MaxX + 12 ? outward : -outward;
                goal = new(p.X + o * reach, p.Y - SideGrip.Y * Scale);
                along = (p.X - (edge?.X ?? p.X)) * -o;
                edge = p; next = Pose.tug;
                FacingRight = gripped || Math.Abs(goal.X - Pos.X) < 30 ? o < 0 : goal.X > Pos.X;
                break;
            }
            case Grab.File:
                goal = new(cursor.X, cursor.Y - HangGrip * Scale - 10); next = Pose.carry;
                if (Math.Abs(Sway) > 0.08) FacingRight = Sway < 0;
                break;
            default:
            {
                var p = g is Grab.Bottom b ? b.At : ((Grab.Top)g).At;
                var hang = g is Grab.Top ? p.Y > bounds.MaxY : p.Y - HangGrip * Scale > bounds.MinY - 6;
                if (!gripped) FacingRight = Pos.X < cursor.X;
                double dir = FacingRight ? 1 : -1;
                goal = hang ? new(p.X, p.Y - HangGrip * Scale) : new(p.X - dir * PerchGrip * Scale, p.Y);
                along = p.Y - (edge?.Y ?? p.Y);
                edge = p; next = hang ? Pose.hang : Pose.perch;
                break;
            }
        }
        var v = Clamp(along / Math.Max(dt, 0.001) / 160, -1, 1);
        Effort += (v - Effort) * Math.Min(1, dt * 9);
        worked += Math.Abs(Effort) * dt;
        lastActive = now;

        var from = Pos;
        if (gripped) Pos = goal;
        else
        {
            Move(goal, Math.Max(goal.To(Pos) * 14, 700), dt);
            gripped = goal.To(Pos) < 4;
        }
        Speed = Pos.To(from) / Math.Max(dt, 0.001);
        var turn = next switch { Pose.tug => 1.2, Pose.perch => 0.9, Pose.carry => Math.Min(Math.Abs(Sway) * 2, 0.7), _ => 0 };
        Heading = gripped ? turn * (FacingRight ? 1 : -1) : Math.Atan2(goal.X - from.X, -(goal.Y - from.Y) * 1.5);
        Set(gripped ? next : Pose.run);
    }

    /// Four direction changes within a second is a shake: gentle makes it purr, hard makes it dizzy.
    void TrackShake(double dx)
    {
        if (Math.Abs(dx) <= 0.5) return;
        double dir = dx > 0 ? 1 : -1;
        if (dir != strokeDir)
        {
            if (strokeLen > 40) strokes.Add((now, strokeLen / Math.Max(now - strokeStart, 0.016)));
            strokeDir = dir; strokeLen = 0; strokeStart = now;
        }
        strokeLen += Math.Abs(dx);
        strokes.RemoveAll(s => now - s.Time > 1);
        if (strokes.Count < 4) return;
        var mean = strokes.Average(s => s.Speed);
        strokes.Clear();
        if (mean > 2200) Force(Pose.dizzy, 3.6); else Force(Pose.purr, 2.6);
    }
}
