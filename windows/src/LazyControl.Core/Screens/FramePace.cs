namespace LazyControl.Core;

public readonly record struct NextPicture(uint Number, bool IsAlone, int Bits);

public sealed class FramePace(int maxRate, int maxBits)
{
    private const int MaxOnTheWay = 3;
    private const int MinBits = 1000;
    private const double SlowMs = 150;
    private const double SecondMs = 1000;
    private const double CalmMs = 5000;
    private const double EarlyShare = 0.25;
    private const double Lower = 0.75;
    private const double Higher = 1.1;
    private const int BitsPerByte = 8;
    private readonly Queue<(double At, int Size)> _sizes = [];
    private readonly SortedDictionary<uint, double?> _onTheWay = [];
    private double _due = double.NegativeInfinity;
    private double _loweredAt = double.NegativeInfinity;
    private double _calmSince = double.PositiveInfinity;
    private double _askedAt = double.NegativeInfinity;
    private double? _aloneAt = double.NegativeInfinity;
    private uint _last;
    private uint _lastSent;

    public int Bits { get; private set; } = Math.Max(MinBits, maxBits / 2);

    public NextPicture? Next(double now, bool hasChanged)
    {
        if (_aloneAt is { } from ? now < from : !hasChanged) return null;
        var interval = SecondMs / maxRate;
        if (now < _due - interval * EarlyShare || _onTheWay.Count >= MaxOnTheWay || BitsOfLastSecond(now) > maxBits * SecondMs) return null;
        _due = Math.Max(_due + interval, now);
        var isAlone = _aloneAt is not null;
        _aloneAt = null;
        _onTheWay[++_last] = null;
        return new(_last, isAlone, Bits);
    }

    public bool Sent(uint number, int size, double now)
    {
        if (!_onTheWay.TryGetValue(number, out var sentAt) || sentAt is not null) return false;
        if (size is < 1 or > ScreenFrame.MaxPicture)
        {
            if (size > ScreenFrame.MaxPicture) SlowDown(now);
            StartAlone();
            return false;
        }
        if (double.IsPositiveInfinity(_calmSince)) _calmSince = now;
        _onTheWay[number] = now;
        _lastSent = number;
        _sizes.Enqueue((now, size));
        return true;
    }

    public void Drop(uint number) => _onTheWay.Remove(number);

    public void Shown(uint number, double now)
    {
        if (number > _lastSent) throw new InvalidDataException("A picture was reported that was never sent.");
        var reported = _onTheWay.TakeWhile(waiting => waiting.Key <= number).ToList();
        if (reported.Count == 0) return;
        foreach (var (shown, _) in reported) _onTheWay.Remove(shown);
        if (reported.Max(waiting => now - waiting.Value) > SlowMs)
        {
            _calmSince = now;
            if (now - _loweredAt >= SecondMs) SlowDown(now);
        }
        else if (now - _calmSince >= CalmMs)
        {
            _calmSince = now;
            Bits = Math.Min(maxBits, (int)(Bits * Higher));
        }
    }

    public void Ask(double now)
    {
        if (_aloneAt is not null) return;
        StartAlone();
        _aloneAt = _askedAt = Math.Max(now, _askedAt + SecondMs);
    }

    public void StartAlone()
    {
        foreach (var (unsent, _) in _onTheWay.Where(waiting => waiting.Value is null).ToList()) _onTheWay.Remove(unsent);
        _aloneAt = double.NegativeInfinity;
    }

    public void StartConnection()
    {
        _onTheWay.Clear();
        StartAlone();
    }

    private void SlowDown(double now)
    {
        _loweredAt = _calmSince = now;
        Bits = Math.Max(MinBits, (int)(Bits * Lower));
    }

    private double BitsOfLastSecond(double now)
    {
        while (_sizes.TryPeek(out var oldest) && now - oldest.At >= SecondMs) _sizes.Dequeue();
        return _sizes.Sum(sent => (double)sent.Size) * BitsPerByte;
    }
}
