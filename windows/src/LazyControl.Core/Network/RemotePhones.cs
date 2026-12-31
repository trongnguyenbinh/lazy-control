namespace LazyControl.Core;

internal sealed class RemotePhones(IPcPort port, DeviceProfileStore profiles, TimeProvider clock, Action<string, PcMessageType, byte[]> send)
{
    private const int MaxMessages = 2000;
    private static readonly TimeSpan MessageWindow = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan EnterDistance = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(10);
    private readonly Dictionary<string, Session> _sessions = [];
    private readonly Dictionary<string, Traffic> _traffic = [];

    public bool IsLocked { get; set; }

    public PhoneState StateOf(string address) => profiles.For(address) is not { IsAllowedPhone: true } ? PhoneState.Off
        : IsLocked ? PhoneState.Locked
        : PhoneState.Ready;

    public void Greet(string address, int version)
    {
        _sessions.Remove(address);
        if (version < PcHello.PhoneVersion || profiles.For(address) is not { IsPhone: true }) return;
        var session = _sessions[address] = new();
        Tell(address, session, StateOf(address));
    }

    public void ForgetLost()
    {
        var connected = port.Devices.Select(device => device.Address).ToHashSet();
        foreach (var address in _sessions.Keys.Where(address => !connected.Contains(address)).ToList()) _sessions.Remove(address);
    }

    public void Tell(string? controller, PhoneState stateOfController)
    {
        foreach (var (address, session) in _sessions) Tell(address, session, address == controller ? stateOfController : StateOf(address));
    }

    public bool SendsTooMuch(string address) => TrafficOf(address).Messages.IsOver(clock);

    public bool EntersTooSoon(string address)
    {
        var traffic = TrafficOf(address);
        var isTooSoon = traffic.Entered is { } entered && clock.GetElapsedTime(entered) < EnterDistance;
        traffic.Entered = clock.GetTimestamp();
        return isTooSoon;
    }

    public bool IsFirstInAWhile(string address)
    {
        if (_sessions.GetValueOrDefault(address) is not { } session) return false;
        var isFirst = !session.HasControlled || session.Ended is { } ended && clock.GetElapsedTime(ended) >= QuietTime;
        session.HasControlled = true;
        return isFirst;
    }

    public void Ended(string address)
    {
        if (_sessions.GetValueOrDefault(address) is { } session) session.Ended = clock.GetTimestamp();
    }

    private void Tell(string address, Session session, PhoneState state)
    {
        if (session.Told == state) return;
        session.Told = state;
        send(address, PcMessageType.ControlState, PcJson.Write(PhoneControl.Of(state)));
    }

    private Traffic TrafficOf(string address)
    {
        if (!_traffic.TryGetValue(address, out var traffic)) _traffic[address] = traffic = new();
        return traffic;
    }

    private sealed class Session
    {
        public PhoneState? Told { get; set; }
        public bool HasControlled { get; set; }
        public long? Ended { get; set; }
    }

    private sealed class Traffic
    {
        public Rate Messages { get; } = new();
        public long? Entered { get; set; }
    }

    private sealed class Rate
    {
        private readonly long[] _times = new long[MaxMessages];
        private int _next;
        private int _count;

        public bool IsOver(TimeProvider clock)
        {
            var isOver = _count == MaxMessages && clock.GetElapsedTime(_times[_next]) < MessageWindow;
            _times[_next] = clock.GetTimestamp();
            _next = (_next + 1) % MaxMessages;
            if (_count < MaxMessages) _count++;
            return isOver;
        }
    }
}
