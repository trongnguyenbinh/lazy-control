using System.Globalization;

namespace LazyControl.Trial.Lan;

public sealed class RoundTrips
{
    private const int HalfPercent = 50;
    private const int MostPercent = 95;
    private readonly List<TimeSpan> _answered;

    public RoundTrips(IEnumerable<TimeSpan?> trips)
    {
        var all = trips.ToList();
        Sent = all.Count;
        _answered = all.OfType<TimeSpan>().Order().ToList();
    }

    public int Sent { get; }
    public int Lost => Sent - _answered.Count;
    public TimeSpan? Half => Within(HalfPercent);
    public TimeSpan? Most => Within(MostPercent);

    public RoundTrips Without(TimeSpan time) =>
        new(_answered.Select(trip => (TimeSpan?)(trip > time ? trip - time : TimeSpan.Zero)).Concat(Enumerable.Repeat<TimeSpan?>(null, Lost)));

    public bool IsWithin(TimeSpan? half, TimeSpan most) => (half is null || Half < half) && Most < most;

    public override string ToString() => $"half {Text(Half)}, 95 % {Text(Most)}, lost {Lost} of {Sent}";

    public static string Seconds(TimeSpan time) => time.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";

    public static string Text(TimeSpan? time) =>
        time is { } known ? known.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : "lost";

    private TimeSpan? Within(int percent)
    {
        var rank = (Sent * percent + 99) / 100;
        return rank > 0 && rank <= _answered.Count ? _answered[rank - 1] : null;
    }
}
