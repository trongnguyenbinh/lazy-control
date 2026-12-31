using System.Text;

namespace LazyControl.Core;

public enum EnterResult { Accepted, Refused, TakenBack }

public enum WriteResult { Sent, MouseOnly, Refused }

public interface IPcEntrance
{
    event Action<string, double>? EdgeReached;
    event Action<string>? TakenBack;
    event Action<string>? Blocked;
    event Action<string>? Unblocked;
    event Action? StatesChanged;
    PhoneControl? StateOf(string address);
    Task<EnterResult> EnterAsync(string address, ScreenEdge? edge, double fraction);
    Task<WriteResult> WriteAsync(string address, string text);
    Task LeaveAsync(string address);
}

public sealed class PcEntrance : IPcEntrance
{
    private const int ReplyLimitMs = 800;
    private readonly IPcPort _port;
    private readonly object _gate = new();
    private readonly Dictionary<string, PhoneControl> _states = [];
    private string? _entered;
    private bool _isTakenBack;
    private TaskCompletionSource<EnterResult>? _reply;

    public PcEntrance(IPcPort port)
    {
        _port = port;
        port.Received += Handle;
        port.Connected += (address, _) => Forget([address]);
        port.DevicesChanged += ForgetLost;
    }

    public event Action<string, double>? EdgeReached;
    public event Action<string>? TakenBack;
    public event Action<string>? Blocked;
    public event Action<string>? Unblocked;
    public event Action? StatesChanged;

    public PhoneControl? StateOf(string address)
    {
        lock (_gate) return _states.GetValueOrDefault(address);
    }

    public bool GivesWayTo(string address, DeviceKind kind, string ownAddress)
    {
        lock (_gate) return kind != DeviceKind.Phone && _entered == address && _reply is not null && string.CompareOrdinal(ownAddress, address) > 0;
    }

    public async Task<EnterResult> EnterAsync(string address, ScreenEdge? edge, double fraction)
    {
        var reply = new TaskCompletionSource<EnterResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_states.GetValueOrDefault(address) is { IsReady: false }) return EnterResult.Refused;
            _entered = address;
            _reply = reply;
            _isTakenBack = false;
        }
        _port.SetControl(address, true);
        try
        {
            await _port.SendAsync(address, PcMessageType.Enter, PcJson.Write(new PcEnter((int?)edge, fraction)))
                .WaitAsync(TimeSpan.FromMilliseconds(ReplyLimitMs)).ConfigureAwait(false);
            return await reply.Task.WaitAsync(TimeSpan.FromMilliseconds(ReplyLimitMs)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return EnterResult.Refused;
        }
        finally
        {
            lock (_gate)
                if (_reply == reply) _reply = null;
        }
    }

    public async Task<WriteResult> WriteAsync(string address, string text)
    {
        lock (_gate)
        {
            if (_entered != address || _isTakenBack || _states.GetValueOrDefault(address) is not { } state) return WriteResult.Refused;
            if (!state.CanType) return state.IsMouseOnly ? WriteResult.MouseOnly : WriteResult.Refused;
        }
        try
        {
            await _port.SendAsync(address, PcMessageType.Write, Encoding.UTF8.GetBytes(text)).ConfigureAwait(false);
            return WriteResult.Sent;
        }
        catch (MessageNotTakenException error)
        {
            return error.IsMouseOnly ? WriteResult.MouseOnly : WriteResult.Refused;
        }
    }

    public Task LeaveAsync(string address)
    {
        lock (_gate)
        {
            if (_entered != address) return Task.CompletedTask;
            _entered = null;
        }
        _port.SetControl(address, false);
        return _port.SendAsync(address, PcMessageType.Leave);
    }

    private void Handle(string address, PcMessage message)
    {
        if (message.Type == PcMessageType.ControlState)
        {
            Learn(address, message.AsControlState);
            return;
        }
        if (message.Type is not (PcMessageType.EnterReply or PcMessageType.Edge or PcMessageType.TakeBack or PcMessageType.Blocked)) return;
        if (message.Type == PcMessageType.TakeBack)
        {
            TakeBack(address, EnterResult.TakenBack);
            return;
        }
        lock (_gate)
        {
            if (_entered != address) return;
            if (_reply is { } reply)
            {
                if (message.Type != PcMessageType.EnterReply) return;
                reply.TrySetResult(message.AsFlag ? EnterResult.Accepted : EnterResult.Refused);
                _reply = null;
                return;
            }
        }
        if (message.Type == PcMessageType.Edge) EdgeReached?.Invoke(address, message.AsFraction);
        else if (message.Type == PcMessageType.Blocked) (message.AsFlag ? Blocked : Unblocked)?.Invoke(address);
    }

    private void TakeBack(string address, EnterResult whileEntering)
    {
        lock (_gate)
        {
            if (_entered != address || _isTakenBack) return;
            _isTakenBack = true;
            if (_reply is { } reply)
            {
                reply.TrySetResult(whileEntering);
                _reply = null;
                return;
            }
        }
        TakenBack?.Invoke(address);
    }

    private void Learn(string address, PhoneControl state)
    {
        lock (_gate) _states[address] = state;
        if (!state.IsReady) TakeBack(address, EnterResult.Refused);
        StatesChanged?.Invoke();
    }

    private void ForgetLost()
    {
        var connected = _port.Devices.Select(device => device.Address).ToHashSet();
        List<string> lost;
        lock (_gate) lost = _states.Keys.Where(address => !connected.Contains(address)).ToList();
        Forget(lost);
    }

    private void Forget(IReadOnlyList<string> addresses)
    {
        lock (_gate)
            if (addresses.Count(_states.Remove) == 0) return;
        StatesChanged?.Invoke();
    }
}
