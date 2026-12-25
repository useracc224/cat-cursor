namespace CatCursor;

// As on the Mac: 1 point is 1/96 inch at 100 % scaling, and y points up.
readonly record struct P(double X, double Y)
{
    public double To(P b) => Math.Sqrt((b.X - X) * (b.X - X) + (b.Y - Y) * (b.Y - Y));
}

readonly record struct R(double X, double Y, double W, double H)
{
    public double MinX => X; public double MaxX => X + W; public double MidX => X + W / 2;
    public double MinY => Y; public double MaxY => Y + H; public double MidY => Y + H / 2;
    public bool Contains(P p) => p.X >= MinX && p.X < MaxX && p.Y >= MinY && p.Y < MaxY;
    public bool Intersects(R o) => MinX < o.MaxX && o.MinX < MaxX && MinY < o.MaxY && o.MinY < MaxY;
    public R Inset(double dx, double dy) => new(X + dx, Y + dy, W - 2 * dx, H - 2 * dy);
    public R Offset(P d) => new(X + d.X, Y + d.Y, W, H);
}

static class Rand
{
    public static double In(double a, double b) => a + Random.Shared.NextDouble() * (b - a);
    public static bool Coin() => Random.Shared.Next(2) == 0;
    public static T Of<T>(IReadOnlyList<T> all) => all[Random.Shared.Next(all.Count)];
}
