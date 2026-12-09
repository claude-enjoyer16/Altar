namespace Altar.Core.Tracking;

public readonly record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public static Rect FromXywh(int x, int y, int w, int h) => new(x, y, x + w, y + h);
}

[Flags]
public enum Edges { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

public static class AltDragMath
{
    public const int MinWidth = 200, MinHeight = 150;

    public static Edges ResizeEdgesAt(Rect r, int x, int y)
    {
        var col = r.Width <= 0 ? 1 : Math.Clamp((x - r.Left) * 3 / r.Width, 0, 2);
        var row = r.Height <= 0 ? 1 : Math.Clamp((y - r.Top) * 3 / r.Height, 0, 2);
        if (col == 1 && row == 1)
        {
            col = x < r.Left + r.Width / 2 ? 0 : 2;
            row = y < r.Top + r.Height / 2 ? 0 : 2;
        }
        var e = Edges.None;
        if (col == 0) e |= Edges.Left;
        if (col == 2) e |= Edges.Right;
        if (row == 0) e |= Edges.Top;
        if (row == 2) e |= Edges.Bottom;
        return e;
    }

    public static Rect Move(Rect start, int dx, int dy) =>
        new(start.Left + dx, start.Top + dy, start.Right + dx, start.Bottom + dy);

    public static Rect Resize(Rect start, Edges edges, int dx, int dy)
    {
        int l = start.Left, t = start.Top, r = start.Right, b = start.Bottom;
        if (edges.HasFlag(Edges.Left)) l = Math.Min(l + dx, r - MinWidth);
        if (edges.HasFlag(Edges.Right)) r = Math.Max(r + dx, l + MinWidth);
        if (edges.HasFlag(Edges.Top)) t = Math.Min(t + dy, b - MinHeight);
        if (edges.HasFlag(Edges.Bottom)) b = Math.Max(b + dy, t + MinHeight);
        return new Rect(l, t, r, b);
    }

    public static Rect SnapMove(Rect r, IReadOnlyList<Rect> targets, int threshold)
    {
        var dx = BestDelta(new[] { r.Left, r.Right }, XEdges(r, targets, threshold), threshold);
        var dy = BestDelta(new[] { r.Top, r.Bottom }, YEdges(r, targets, threshold), threshold);
        return Move(r, dx, dy);
    }

    public static Rect SnapResize(Rect r, Edges edges, IReadOnlyList<Rect> targets, int threshold)
    {
        var xs = XEdges(r, targets, threshold);
        var ys = YEdges(r, targets, threshold);
        int l = r.Left, t = r.Top, right = r.Right, b = r.Bottom;
        if (edges.HasFlag(Edges.Left)) l += BestDelta(new[] { l }, xs, threshold);
        if (edges.HasFlag(Edges.Right)) right += BestDelta(new[] { right }, xs, threshold);
        if (edges.HasFlag(Edges.Top)) t += BestDelta(new[] { t }, ys, threshold);
        if (edges.HasFlag(Edges.Bottom)) b += BestDelta(new[] { b }, ys, threshold);
        if (right - l < MinWidth || b - t < MinHeight) return r;
        return new Rect(l, t, right, b);
    }

    private static List<int> XEdges(Rect r, IReadOnlyList<Rect> targets, int threshold) =>
        targets.Where(o => o.Top - threshold < r.Bottom && r.Top < o.Bottom + threshold)
               .SelectMany(o => new[] { o.Left, o.Right }).ToList();

    private static List<int> YEdges(Rect r, IReadOnlyList<Rect> targets, int threshold) =>
        targets.Where(o => o.Left - threshold < r.Right && r.Left < o.Right + threshold)
               .SelectMany(o => new[] { o.Top, o.Bottom }).ToList();

    private static int BestDelta(IEnumerable<int> ours, IReadOnlyList<int> theirs, int threshold)
    {
        int? best = null;
        foreach (var a in ours)
            foreach (var b in theirs)
            {
                var d = b - a;
                if (Math.Abs(d) <= threshold && (best == null || Math.Abs(d) < Math.Abs(best.Value))) best = d;
            }
        return best ?? 0;
    }
}
