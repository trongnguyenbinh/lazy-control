using System.Collections.Concurrent;
using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Phones;

internal sealed class SimulatedPhone : IDisposable
{
    private readonly PhonePeer _peer;
    private readonly ConcurrentQueue<string> _log = [];
    private readonly PeriodicTimer _alive = new(TimeSpan.FromMilliseconds(100));
    private string _state = "off";
    private byte _held;
    private bool _isControlled;

    public SimulatedPhone(PhonePeer peer)
    {
        _peer = peer;
        peer.Received += Handle;
        _ = StayAliveAsync();
    }

    public string Address => _peer.Address;
    public IReadOnlyList<string> Log => [.. _log];
    public bool IsSilent { get; set; }
    public bool HasOtherPc { get; set; }
    public bool Answers { get; set; } = true;

    public Task ConnectAsync() => _peer.ConnectAsync();

    public Task TellAsync(string state, bool typing = true)
    {
        _state = state;
        return _peer.SendJsonAsync(PcMessageType.ControlState, "{\"state\":\"" + state + "\",\"typing\":" + (typing ? "true" : "false") + "}");
    }

    public Task SendAsync(PcMessageType type, params byte[] content) => _peer.SendAsync("", type, content);

    public Task PushBackAsync(double fraction) => SendAsync(PcMessageType.Edge, PcMessage.Fraction(fraction));

    public async Task StopAsync(string state)
    {
        End();
        await SendAsync(PcMessageType.TakeBack);
        await TellAsync(state);
    }

    public void Dispose()
    {
        _alive.Dispose();
        _peer.Dispose();
    }

    private void Handle(string address, PcMessage message)
    {
        switch (message.Type)
        {
            case PcMessageType.Enter:
                _log.Enqueue($"enter {Encoding.UTF8.GetString(message.Content)}");
                if (!Answers) break;
                _isControlled = _state == "ready" && !HasOtherPc;
                _ = SendAsync(PcMessageType.EnterReply, _isControlled ? (byte)1 : (byte)0);
                break;
            case PcMessageType.Leave:
                _log.Enqueue("leave");
                End();
                break;
            case PcMessageType.Report when _isControlled:
                Play(message.Content);
                break;
            case PcMessageType.Write when _isControlled:
                _log.Enqueue($"write {Encoding.UTF8.GetString(message.Content)}");
                break;
            case PcMessageType.Place or PcMessageType.Text or PcMessageType.Picture or PcMessageType.Manage or PcMessageType.Report or PcMessageType.Write:
                _log.Enqueue($"forbidden {message.Type}");
                break;
        }
    }

    private void Play(byte[] report)
    {
        if (report[0] != 2)
        {
            _log.Enqueue(Convert.ToHexStringLower(report));
            return;
        }
        var buttons = report[1];
        if (buttons != _held) _log.Enqueue(buttons == 0 ? "lift" : $"press {buttons}");
        _held = buttons;
        if (report.Skip(2).Any(value => value != 0))
            _log.Enqueue($"move {BitConverter.ToInt16(report, 2)} {BitConverter.ToInt16(report, 4)} {(sbyte)report[6]} {(sbyte)report[7]}");
    }

    private void End()
    {
        if (_isControlled && _held != 0) _log.Enqueue("cancel");
        _held = 0;
        _isControlled = false;
    }

    private async Task StayAliveAsync()
    {
        while (await _alive.WaitForNextTickAsync())
            if (_peer.IsConnected && !IsSilent) _ = SendAsync(PcMessageType.Alive).ContinueWith(sent => sent.Exception);
    }
}
