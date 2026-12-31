namespace LazyControl.Core;

public enum ScreenEdge { Left, Top, Right, Bottom }

public readonly record struct ScreenRect(string Name, int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;

    public bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;

    internal long DistanceSquared(int x, int y)
    {
        long dx = x - Math.Clamp(x, Left, Right - 1);
        long dy = y - Math.Clamp(y, Top, Bottom - 1);
        return dx * dx + dy * dy;
    }
}

public readonly record struct EdgeHit(string Monitor, ScreenEdge Edge, double Fraction, int Overshoot);

public sealed class ScreenLayout(IReadOnlyList<ScreenRect> screens)
{
    private const int ReturnInset = 3;

    public IReadOnlyList<ScreenRect> Screens => screens;

    public (int X, int Y)? Center => screens.Count == 0
        ? null
        : (screens[0].Left + screens[0].Width / 2, screens[0].Top + screens[0].Height / 2);

    public EdgeHit? HitAt(int x, int y)
    {
        if (screens.Count == 0 || screens.Any(screen => screen.Contains(x, y))) return null;

        var screen = screens.MinBy(candidate => candidate.DistanceSquared(x, y));
        var (edge, overshoot) = new[]
        {
            (Edge: ScreenEdge.Left, Overshoot: screen.Left - x),
            (Edge: ScreenEdge.Top, Overshoot: screen.Top - y),
            (Edge: ScreenEdge.Right, Overshoot: x - (screen.Right - 1)),
            (Edge: ScreenEdge.Bottom, Overshoot: y - (screen.Bottom - 1))
        }.MaxBy(side => side.Overshoot);

        var fraction = edge is ScreenEdge.Left or ScreenEdge.Right
            ? (double)(y - screen.Top) / screen.Height
            : (double)(x - screen.Left) / screen.Width;
        return new(screen.Name, edge, Math.Clamp(fraction, 0, 1), overshoot);
    }

    public (int X, int Y)? Nearest(int x, int y)
    {
        if (screens.Count == 0) return null;
        var screen = screens.MinBy(candidate => candidate.DistanceSquared(x, y));
        return (Math.Clamp(x, screen.Left, screen.Right - 1), Math.Clamp(y, screen.Top, screen.Bottom - 1));
    }

    public string? OuterMost(ScreenEdge edge) => screens.Count == 0 ? null : (edge switch
    {
        ScreenEdge.Left => screens.MinBy(screen => screen.Left),
        ScreenEdge.Top => screens.MinBy(screen => screen.Top),
        ScreenEdge.Right => screens.MaxBy(screen => screen.Right),
        _ => screens.MaxBy(screen => screen.Bottom)
    }).Name;

    public static ScreenEdge Opposite(ScreenEdge edge) => edge switch
    {
        ScreenEdge.Left => ScreenEdge.Right,
        ScreenEdge.Top => ScreenEdge.Bottom,
        ScreenEdge.Right => ScreenEdge.Left,
        _ => ScreenEdge.Top
    };

    public bool IsOuter(string monitor, ScreenEdge edge)
    {
        if (Find(monitor) is not { } screen) return false;
        var middleX = screen.Left + screen.Width / 2;
        var middleY = screen.Top + screen.Height / 2;
        var (x, y) = edge switch
        {
            ScreenEdge.Left => (screen.Left - 1, middleY),
            ScreenEdge.Right => (screen.Right, middleY),
            ScreenEdge.Top => (middleX, screen.Top - 1),
            _ => (middleX, screen.Bottom)
        };
        return !screens.Any(other => other.Contains(x, y));
    }

    public IEnumerable<(string Monitor, ScreenEdge Edge)> EdgesNear(int x, int y, int distance)
    {
        if (Nearest(x, y) is not var (nearX, nearY)) return [];
        var screen = screens.First(candidate => candidate.Contains(nearX, nearY));
        return new[]
        {
            (Edge: ScreenEdge.Left, Gap: nearX - screen.Left),
            (Edge: ScreenEdge.Top, Gap: nearY - screen.Top),
            (Edge: ScreenEdge.Right, Gap: screen.Right - 1 - nearX),
            (Edge: ScreenEdge.Bottom, Gap: screen.Bottom - 1 - nearY)
        }.Where(side => side.Gap < distance).OrderBy(side => side.Gap).Select(side => (screen.Name, side.Edge));
    }

    public ScreenRect? StripOn(string monitor, ScreenEdge edge, int thickness) => Find(monitor) is not { } screen ? null : edge switch
    {
        ScreenEdge.Left => screen with { Right = screen.Left + thickness },
        ScreenEdge.Top => screen with { Bottom = screen.Top + thickness },
        ScreenEdge.Right => screen with { Left = screen.Right - thickness },
        _ => screen with { Top = screen.Bottom - thickness }
    };

    public (int X, int Y)? PointOn(string? monitor, ScreenEdge edge, double fraction)
    {
        if (Find(monitor) is not { } screen) return null;
        var x = screen.Left + (int)(Math.Clamp(fraction, 0, 1) * (screen.Width - 1));
        var y = screen.Top + (int)(Math.Clamp(fraction, 0, 1) * (screen.Height - 1));
        return edge switch
        {
            ScreenEdge.Left => (screen.Left + ReturnInset, y),
            ScreenEdge.Right => (screen.Right - 1 - ReturnInset, y),
            ScreenEdge.Top => (x, screen.Top + ReturnInset),
            _ => (x, screen.Bottom - 1 - ReturnInset)
        };
    }

    private ScreenRect? Find(string? monitor)
    {
        foreach (var screen in screens)
            if (screen.Name == monitor) return screen;
        return null;
    }
}

public sealed class EdgePush
{
    private const int Threshold = 15;
    private const int ResetMs = 500;
    private EdgeHit _last;
    private int _pushed;
    private long _lastMs = long.MinValue / 2;

    public bool Feed(EdgeHit hit, long nowMs)
    {
        if (nowMs - _lastMs > ResetMs || hit.Monitor != _last.Monitor || hit.Edge != _last.Edge) _pushed = 0;
        _last = hit;
        _lastMs = nowMs;
        _pushed += hit.Overshoot;
        if (_pushed < Threshold) return false;
        _pushed = 0;
        return true;
    }
}
