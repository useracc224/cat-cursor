using System.Diagnostics;
using System.Media;
using Microsoft.Win32;
using static CatCursor.Win32;

namespace CatCursor;

/// The tray icon and the clock: App.swift for Windows.
sealed unsafe class App : ApplicationContext
{
    static readonly Size toySize = new(130, 110), featherSize = new(210, 210);
    static readonly P toyFoot = new(65, 40);
    static readonly Pose[] calmPoses = [Pose.sit, Pose.lie, Pose.sleep], idlePoses = [Pose.look, Pose.groom, Pose.scratch, Pose.yawn, Pose.stalk, Pose.tail, Pose.yarn, Pose.butterfly, Pose.dance, Pose.sharpen, Pose.belly, Pose.meerkat, Pose.beg, Pose.eat, Pose.boxed, Pose.boxNap,
        Pose.ponder, Pose.joy, Pose.cry, Pose.starry, Pose.love, Pose.shock, Pose.speechless, Pose.melt, Pose.fired, Pose.shy, Pose.sulk];

    readonly RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\CatCursor");
    bool roams, muted; readonly List<ToyKind> toysOut;

    readonly Cat cat = new(); readonly DragWatcher drag = new();
    readonly Overlay window = new(Pixels(Cat.Canvas));
    readonly Dictionary<ToyKind, (Overlay Window, double Angle, bool Left, bool Hidden)> toys = [];
    readonly NotifyIcon tray; readonly ToolStripMenuItem shown, toyMenu; readonly ToolStripMenuItem[] modes;
    readonly System.Windows.Forms.Timer timer = new();
    readonly SoundPlayer sound = new(Meow.Sound()); readonly VolumeWatcher volume = new();
    double meowed = -1, listened, raised, last = Now();
    (double Time, Pose? Pose) drawn;
    Brain brain = new(Screens.Pointer());
    List<R> screens = Screens.All(); R? home; // the screen the cat is on
    bool quitting;

    static double Now() => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    static Size Pixels(SizeF s) => new((int)Math.Ceiling(s.Width * Screens.Scale), (int)Math.Ceiling(s.Height * Screens.Scale));

    public App()
    {
        roams = settings.GetValue("roams") is 1; muted = settings.GetValue("muted") is 1;
        toysOut = [.. (settings.GetValue("toys") as string[] ?? []).Where(t => Enum.IsDefined(typeof(ToyKind), t)).Select(t => Enum.Parse<ToyKind>(t))];

        var menu = new ContextMenuStrip();
        ToolStripMenuItem Item(string title, bool on, Action<ToolStripMenuItem> click) { var i = new ToolStripMenuItem(title) { Checked = on }; i.Click += (_, _) => click(i); return i; }
        shown = Item("Hiện mèo", true, ToggleCat);
        modes = [Item("Theo chuột", !roams, _ => SetMode(false)), Item("Tự đi chơi", roams, _ => SetMode(true))];
        toyMenu = new("Đồ chơi") { Enabled = roams }; // toys are only out while the cat plays on its own
        foreach (var k in Enum.GetValues<ToyKind>()) toyMenu.DropDownItems.Add(Item(Toy.Title(k), toysOut.Contains(k), i => ToggleToy(k, i)));
        menu.Items.AddRange([shown, new ToolStripSeparator(), .. modes, toyMenu, new ToolStripSeparator(),
            Item("Tiếng meow", !muted, i => { muted = !muted; settings.SetValue("muted", muted ? 1 : 0); i.Checked = !muted; }), new ToolStripSeparator(),
            Item("Mèo của bitan paul (@bitan_builds) trên X", false, _ => Process.Start(new ProcessStartInfo("https://x.com/bitan_builds/status/2136065279038029899") { UseShellExecute = true })),
            Item("Thoát", false, _ => Quit())]);
        tray = new() { Icon = new Icon(typeof(App).Assembly.GetManifestResourceStream("cat.ico")!, SystemInformation.SmallIconSize), Text = "Cat Cursor", ContextMenuStrip = menu, Visible = true };

        window.Down = () => brain.Pick(); window.Up = () => brain.PutDown();
        window.RawInput = Listen;
        var mouse = new RAWINPUTDEVICE { Page = 1, Usage = 2, Flags = 0x100, Window = window.Handle }; // also while other apps are in front
        RegisterRawInputDevices(&mouse, 1, (uint)sizeof(RAWINPUTDEVICE));
        SystemEvents.DisplaySettingsChanged += ScreensChanged;
        timer.Tick += (_, _) => Tick();
        Start();
    }

    void ScreensChanged(object? s, EventArgs e) => screens = Screens.All();

    void Start()
    {
        last = Now();
        brain = new(Screens.Pointer()) { Roams = roams }; drag.Ended();
        home = null; FindHome(Screens.Pointer());
        brain.Enter(Brain.Room(home!.Value));
        Tick();
        window.Show(true); LayOutToys();
        timer.Start();
    }

    /// Clicks and the wheel, wherever they happen. Unlike a hook it cannot slow the pointer down.
    void Listen(nint input)
    {
        var data = stackalloc byte[64]; uint size = 64;
        if (GetRawInputData(input, 0x10000003, data, &size, 24) is 0 or uint.MaxValue || *(uint*)data != 0) return;
        int flags = *(ushort*)(data + 28), main = SystemInformation.MouseButtonsSwapped ? 1 : 0;
        for (var b = 0; b < 3; b++)
        {
            var button = b < 2 ? b ^ main : b;
            if ((flags & 1 << 2 * b) != 0) { brain.Press(button); if (button == 0 && !roams) drag.Began(Screens.Pointer()); }
            if ((flags & 2 << 2 * b) != 0) { brain.Release(button); if (button == 0) drag.Ended(); }
        }
        if ((flags & 0xC00) != 0) brain.Scroll();
    }

    /// A cat that follows is on the pointer's screen. One that roams stays where it is while that screen exists.
    void FindHome(P mouse)
    {
        if (home is { } h && brain.Roams && !brain.Lifted && screens.Contains(h)) return;
        var f = screens.FirstOrDefault(s => s.Contains(mouse), home is { } old && screens.Contains(old) ? old : screens[0]);
        if (f == home) return;
        home = f; brain.Gates = Brain.GatesOf(f, screens);
    }

    void Tick()
    {
        double now = Now(), dt = Math.Min(now - last, 0.1); var mouse = Screens.Pointer();
        last = now;
        if (now - listened > 0.3) { listened = now; if (volume.Changed()) Mew(now); }
        if (now - raised > 2) { raised = now; foreach (var t in toys.Values) t.Window.Raise(); window.Raise(); }
        FindHome(mouse);
        brain.Tick(dt, mouse, Brain.Room(home!.Value), roams ? null : drag.Update(mouse));
        if (brain.Gone) { Hide(); return; }
        window.At = Corner(brain.Pos, Cat.Feet, window.Size);
        foreach (var t in brain.Toys) ShowToy(t, mouse);
        GetCursorPos(out var p);
        window.Passes(!(brain.Roams && !brain.Leaving && (brain.Lifted || window.Solid(new(p.X - window.At.X, p.Y - window.At.Y)))));
        // Redrawing costs far more than moving the window, so the art runs slower than the motion.
        bool calm = calmPoses.Contains(brain.Pose), idling = idlePoses.Contains(brain.Pose);
        double fps = calm ? 10 : idling ? 20 : 30;
        if (brain.Pose != drawn.Pose || now - drawn.Time >= 1 / fps - 0.004)
        {
            window.Show(cat.Draw(Math.Min(now - drawn.Time, 0.1), brain, Screens.Scale));
            drawn = (now, brain.Pose);
        }
        // The system's clock ticks every 15.6 ms; just under a multiple of that keeps the rate.
        var wait = brain.Lifted || brain.Toys.Any(t => t.Moving) ? 15 : calm || idling ? 46 : brain.Speed > 150 ? 15 : 31;
        if (timer.Interval != wait) timer.Interval = wait;
    }

    /// The upper left pixel of a window whose `foot`, from its lower left corner, is at `pos`.
    static Point Corner(P pos, P foot, Size size) => Screens.Pixel(new(pos.X - foot.X, pos.Y - foot.Y)) - new Size(0, size.Height);

    void ShowToy(Toy t, P mouse)
    {
        if (!toys.TryGetValue(t.Kind, out var s)) return;
        var w = s.Window; var hidden = t.Kind == ToyKind.box && brain.Pose is (Pose.boxed or Pose.boxNap);
        var feather = t.Kind == ToyKind.feather; var foot = feather ? new P(featherSize.Width / 2.0, featherSize.Height / 2.0) : toyFoot;
        w.At = Corner(feather ? mouse : t.Pos, foot, w.Size);
        var left = Math.Abs(t.Vel.X) > 1 ? t.Vel.X < 0 : s.Left;
        if (!w.Visible || s.Angle != t.Angle || s.Left != left || s.Hidden != hidden)
        {
            w.Show(g =>
            {
                if (hidden) return;
                var k = (float)Screens.Scale; g.TranslateTransform((float)foot.X * k, w.Size.Height - (float)foot.Y * k); g.ScaleTransform(k, -k);
                if (t.Kind == ToyKind.mouse && left) g.ScaleTransform(-1, 1);
                Toy.Draw(g, t.Kind, t.Angle);
            });
            w.Show(true);
            toys[t.Kind] = (w, t.Angle, left, hidden);
        }
        w.Passes(!(t.Held != null || !hidden && Toy.Body(t.Kind) is { } b && b.Offset(t.Pos).Contains(mouse)));
    }

    /// Matches the toys on the screen to those ticked in the menu.
    void LayOutToys(bool noticing = false)
    {
        List<ToyKind> want = roams && window.Visible && !brain.Leaving ? toysOut : [];
        brain.Toys.RemoveAll(t => !want.Contains(t.Kind));
        foreach (var k in toys.Keys.Where(k => !want.Contains(k)).ToList()) { toys[k].Window.Dispose(); toys.Remove(k); }
        foreach (var k in want.Where(k => !brain.Toys.Any(t => t.Kind == k)).ToList())
        {
            brain.Add(k, noticing);
            if (toys.ContainsKey(k)) continue;
            var w = new Overlay(Pixels(k == ToyKind.feather ? featherSize : toySize));
            w.Down = () => brain.Toys.Find(t => t.Kind == k)?.Hold(Screens.Pointer());
            w.Up = () => { brain.Toys.Find(t => t.Kind == k)?.Release(); brain.Notice(k); };
            toys[k] = (w, 0, false, false);
        }
    }

    void Mew(double now)
    {
        if (!window.Visible || brain.Leaving) return;
        brain.Meow();
        if (!muted && now - meowed > 0.75) { meowed = now; sound.Play(); }
    }

    void Hide()
    {
        timer.Stop(); window.Show(false); LayOutToys();
        if (quitting) ExitThread();
    }

    void ToggleCat(ToolStripMenuItem i)
    {
        i.Checked = !i.Checked;
        if (!i.Checked) brain.Leave(); else if (window.Visible) { brain.Stay(); LayOutToys(); } else Start();
    }
    void SetMode(bool alone)
    {
        roams = alone; settings.SetValue("roams", roams ? 1 : 0);
        modes[0].Checked = !roams; modes[1].Checked = roams; toyMenu.Enabled = roams;
        if (!brain.Leaving) { brain.Roams = roams; drag.Ended(); LayOutToys(); }
    }
    void ToggleToy(ToyKind k, ToolStripMenuItem i)
    {
        i.Checked = !i.Checked;
        if (i.Checked) toysOut.Add(k); else toysOut.Remove(k);
        settings.SetValue("toys", toysOut.Select(t => t.ToString()).ToArray(), RegistryValueKind.MultiString);
        LayOutToys(true);
    }

    /// The cat leaves first. A second try, or a hidden cat, quits at once.
    void Quit()
    {
        if (quitting || !window.Visible) { ExitThread(); return; }
        quitting = true;
        if (!brain.Leaving) brain.Leave();
    }

    protected override void ExitThreadCore()
    {
        SystemEvents.DisplaySettingsChanged -= ScreensChanged;
        tray.Visible = false; tray.Dispose(); timer.Dispose();
        foreach (var t in toys.Values) t.Window.Dispose();
        window.Dispose(); cat.Dispose();
        base.ExitThreadCore();
    }
}
