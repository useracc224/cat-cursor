using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace CatCursor;

static class Shape
{
    public static GraphicsPath Ellipse(double x, double y, double w, double h) { var p = new GraphicsPath(); p.AddEllipse((float)x, (float)y, (float)w, (float)h); return p; }
    public static GraphicsPath Circle(double x, double y, double r) => Ellipse(x - r, y - r, 2 * r, 2 * r);
    public static GraphicsPath Line(double x, double y, double x2, double y2) { var p = new GraphicsPath(); p.AddLine((float)x, (float)y, (float)x2, (float)y2); return p; }
    public static GraphicsPath Polygon(params double[] xy)
    {
        var p = new GraphicsPath(); p.AddPolygon(Enumerable.Range(0, xy.Length / 2).Select(i => new PointF((float)xy[2 * i], (float)xy[2 * i + 1])).ToArray()); return p;
    }
}

static class Ink
{
    public static readonly Color Amber = Color.FromArgb(234, 183, 60);
    public static Color Hex(int rgb, double alpha = 1) => Color.FromArgb((int)Math.Round(255 * Math.Clamp(alpha, 0, 1)), Color.FromArgb(rgb));
    public static Color Black(double alpha) => Hex(0, alpha);

    /// A canvas over premultiplied pixels, origin top left.
    public static Graphics Canvas(Bitmap b)
    {
        var g = Graphics.FromImage(b);
        g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.Half; g.CompositingQuality = CompositingQuality.HighSpeed;
        return g;
    }
    public static void Fill(this Graphics g, GraphicsPath p, Color c) { p.FillMode = FillMode.Winding; using var b = new SolidBrush(c); g.FillPath(b, p); }
    public static void Stroke(this Graphics g, GraphicsPath p, Color c, double width, bool round = true)
    {
        using var pen = new Pen(c, (float)width) { LineJoin = round ? LineJoin.Round : LineJoin.Miter };
        if (round) { pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; }
        g.DrawPath(pen, p);
    }
    public static void Rim(this Graphics g, GraphicsPath p) => g.Stroke(p, Hex(0xF7F7F2), 5);

    /// Text or a mark, centred on x, y, on a canvas with y up.
    public static void Mark(this Graphics g, string s, double size, double x, double y, Color? color = null, double alpha = 1)
    {
        if (alpha <= 0) return;
        var c = color ?? Color.Black; c = Color.FromArgb((int)(255 * Math.Min(alpha, 1)), c);
        var was = g.Save(); g.TranslateTransform((float)x, (float)y);
        var k = (float)(size / 16);
        switch (s)
        {
            // Windows' own drawing has no colour emoji, so these four are drawn here, 16 units large.
            case "💧": g.ScaleTransform(k, k); g.Fill(Drop(5.2f, 8), Hex(0x4FA8E8, alpha)); g.Fill(Shape.Ellipse(-3, -5, 2.4, 4), Hex(0xFFFFFF, alpha * 0.6)); break;
            case "🔥":
                g.ScaleTransform(k, k); g.Fill(Drop(7, 10), Hex(0xF4582B, alpha)); g.TranslateTransform(0, -1.6f); g.Fill(Drop(4.6f, 6.4f), Hex(0xFBA52C, alpha)); g.TranslateTransform(0, -1.2f); g.Fill(Drop(2.4f, 3.6f), Hex(0xFFE27A, alpha)); break;
            case "💨":
                g.ScaleTransform(k, k);
                using (var puff = new GraphicsPath(FillMode.Winding))
                {
                    foreach (var (px, py, r) in new[] { (-4.0, -1.0, 3.6), (0.5, 1.8, 4.6), (5, -1.2, 3.4), (0.6, -2.4, 3.4) }) puff.AddPath(Shape.Circle(px, py, r), false);
                    g.Stroke(puff, Hex(0x8FA0AD, alpha), 1.6); g.Fill(puff, Hex(0xE6EDF2, alpha));
                }
                break;
            case "💢":
                g.ScaleTransform(k, k);
                for (var i = 0; i < 4; i++) { using var p = new GraphicsPath(); p.AddBezier(2.2f, 8, 2.4f, 3.6f, 3.6f, 2.4f, 8, 2.2f); g.Stroke(p, Hex(0xE0342B, alpha), 2.1); g.RotateTransform(90); }
                break;
            default:
            {
                using var p = new GraphicsPath(); using var font = new FontFamily(s is "!" or "?" ? "Segoe UI Black" : "Segoe UI Symbol");
                p.AddString(s, font, 0, (float)size, PointF.Empty, StringFormat.GenericTypographic);
                var b = p.GetBounds(); g.ScaleTransform(1, -1); g.TranslateTransform(-b.X - b.Width / 2, -b.Y - b.Height / 2);
                g.Fill(p, c); break;
            }
        }
        g.Restore(was);
    }
    /// A drop with its point up.
    static GraphicsPath Drop(float w, float h)
    {
        var p = new GraphicsPath();
        p.AddBezier(0, h, w * 0.35f, h * 0.35f, w, 0, w, -h * 0.35f); p.AddBezier(w, -h * 0.35f, w, -h * 1.05f, -w, -h * 1.05f, -w, -h * 0.35f); p.AddBezier(-w, -h * 0.35f, -w, 0, -w * 0.35f, h * 0.35f, 0, h);
        p.CloseFigure(); return p;
    }
}
