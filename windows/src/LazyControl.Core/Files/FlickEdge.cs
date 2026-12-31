namespace LazyControl.Core;

public readonly record struct FlickTarget(string Address, string Name, ScreenRect Strip);

public sealed class FlickEdge(DeviceProfileStore profiles, Func<ScreenLayout> layout, Func<string, bool> mayGetFiles)
{
    private const int Distance = 40;
    private const int Thickness = 4;

    public FlickTarget? At(int x, int y, FlickTarget? shown)
    {
        var screens = layout();
        if (screens.Nearest(x, y) is not var (nearX, nearY)) return null;
        var targets = new List<FlickTarget>();
        foreach (var (monitor, edge) in screens.EdgesNear(x, y, Distance))
            if (screens.IsOuter(monitor, edge) && profiles.At(monitor, edge) is { IsPc: true, Approved: true } profile
                && mayGetFiles(profile.Address) && screens.StripOn(monitor, edge, Thickness) is { } strip)
                targets.Add(new(profile.Address, profile.Name, strip));
        if (shown is { } current && targets.Contains(current) && current.Strip.Contains(nearX, nearY)) return current;
        return targets.Count > 0 ? targets[0] : null;
    }
}
