using System.Text;
using LazyControl.Core;

internal sealed class Remote : IDisposable
{
    private readonly DeviceProfileStore _profiles;
    private readonly Action<string> _say;
    private readonly RecordingPlayer _player;
    private readonly RemoteControl _remote;
    private readonly object _gate = new();
    private volatile bool _isBusy;
    private string? _controller;

    public Remote(IPcPort port, DeviceProfileStore profiles, Action<string> say)
    {
        _profiles = profiles;
        _say = say;
        _player = new(say);
        _remote = new(port, profiles, () => new([new("One", 0, 0, 1920, 1080)]), _player, _ => !_isBusy);
        _remote.Changed += SayController;
        _remote.Notice += notice => say($"notice {notice}");
        _remote.PhoneStarted += address => say($"remote started {DeviceProfile.PcIdOf(address)}");
        say("remote on");
    }

    public void Run(string[] words)
    {
        switch (words)
        {
            case ["permit", var id, var on]:
                _profiles.Update(DeviceProfile.PcAddress(id), profile => profile?.WithControlsThisPc(on == "1"));
                SayPermission(id);
                break;
            case ["stop", var id]:
                _remote.Stop(DeviceProfile.PcAddress(id));
                SayPermission(id);
                break;
            case ["allow", var id]:
                _profiles.Update(DeviceProfile.PcAddress(id), profile => profile?.AllowedAgain());
                SayPermission(id);
                break;
            case ["permission", var id]:
                SayPermission(id);
                break;
            case ["lock", var on]:
                _remote.SetLocked(on == "1");
                _say($"remote locked {on}");
                break;
            case ["blocked", var on]:
                _player.IsBlocked = on == "1";
                _say($"remote blocked {on}");
                break;
            case ["busy", var on]:
                _isBusy = on == "1";
                if (_isBusy) _remote.TakeBack();
                _say($"remote busy {on}");
                break;
        }
    }

    public void Dispose() => _remote.Dispose();

    private void SayPermission(string id)
    {
        var state = _profiles.For(DeviceProfile.PcAddress(id)) switch
        {
            { MayControlThisPc: true } => "allowed",
            { Approved: true, ControlsThisPc: true } => "stopped",
            _ => "off"
        };
        _say($"remote permission {id} {state}");
    }

    private void SayController()
    {
        lock (_gate)
        {
            var controller = _remote.Controller;
            if (controller == _controller) return;
            _controller = controller;
            _say($"remote controller {(controller is null ? "none" : DeviceProfile.PcIdOf(controller))}");
        }
    }

    private sealed class RecordingPlayer(Action<string> say) : IInputPlayer
    {
        private volatile bool _isBlocked;

        public (int X, int Y) Cursor { get; private set; } = (960, 540);
        public bool IsBlocked
        {
            get => _isBlocked;
            set => _isBlocked = value;
        }

        public int RepeatDelayMs => 60_000;
        public int RepeatIntervalMs => 60_000;

        public void MoveTo(int x, int y)
        {
            Cursor = (x, y);
            say($"played move {x} {y}");
        }

        public void Button(MouseButtons button, bool down) => say($"played button {button} {Way(down)}");
        public void Wheel(int notches, bool horizontal) => say($"played {(horizontal ? "pan" : "wheel")} {notches}");
        public void Key(int keyId, bool down) => say($"played key {keyId:x} {Way(down)}");
        public void VirtualKey(int virtualKey, bool down) => say($"played vk {virtualKey:x} {Way(down)}");
        public void Media(int virtualKey, bool down) => say($"played media {virtualKey:x} {Way(down)}");
        public void Text(string text) => say($"played text {Convert.ToHexStringLower(Encoding.UTF8.GetBytes(text))}");

        private static string Way(bool down) => down ? "down" : "up";
    }
}
