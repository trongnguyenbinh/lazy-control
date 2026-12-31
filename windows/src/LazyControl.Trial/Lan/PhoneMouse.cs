using LazyControl.Core;

namespace LazyControl.Trial.Lan;

public sealed class PhoneMouse : IDisposable
{
    private const double Middle = 0.5;
    private const int BelowTop = 250;
    private readonly IPcPort _port;
    private readonly IPcEntrance _entrance;
    private readonly string _address;
    private readonly CancellationTokenSource _stop = new();
    private MouseButtons _held;

    public PhoneMouse(IPcPort port, IPcEntrance entrance, string address)
    {
        _port = port;
        _entrance = entrance;
        _address = address;
        entrance.TakenBack += TakeBack;
        entrance.Blocked += TellBlocked;
        port.DevicesChanged += CheckLink;
    }

    public CancellationToken Ended => _stop.Token;
    public bool IsTakenBack { get; private set; }
    public bool WasBlocked { get; private set; }

    public async Task EnterAsync()
    {
        switch (await _entrance.EnterAsync(_address, ScreenEdge.Top, Middle).ConfigureAwait(false))
        {
            case EnterResult.Accepted:
                break;
            case EnterResult.TakenBack:
                throw new TrialException("The device took control back while the pointer entered.");
            default:
                throw new TrialException("The device refused control or did not answer. Another PC may control it.");
        }
        await MoveAsync(0, BelowTop).ConfigureAwait(false);
    }

    public Task PressAsync()
    {
        _held = MouseButtons.Left;
        return SendAsync(Hid.Mouse(_held, 0, 0));
    }

    public Task ReleaseAsync()
    {
        _held = MouseButtons.None;
        return SendAsync(Hid.Mouse(_held, 0, 0));
    }

    public Task MoveAsync(int dx, int dy) => SendAsync(Hid.Mouse(_held, dx, dy));

    public Task ScrollAsync(int steps) => SendAsync(Hid.Mouse(_held, 0, 0, steps));

    public async Task LeaveAsync()
    {
        try
        {
            await _entrance.LeaveAsync(_address).ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or OperationCanceledException or ObjectDisposedException)
        {
            return;
        }
    }

    public void Dispose()
    {
        _entrance.TakenBack -= TakeBack;
        _entrance.Blocked -= TellBlocked;
        _port.DevicesChanged -= CheckLink;
    }

    private Task SendAsync(byte[] report) => _port.SendAsync(_address, PcMessageType.Report, new[] { Hid.MouseId }.Concat(report).ToArray());

    private void TakeBack(string address)
    {
        if (address != _address) return;
        IsTakenBack = true;
        _stop.Cancel();
    }

    private void TellBlocked(string address)
    {
        if (address == _address) WasBlocked = true;
    }

    private void CheckLink()
    {
        if (_port.Devices.All(device => device.Address != _address)) _stop.Cancel();
    }
}
