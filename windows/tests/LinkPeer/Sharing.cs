using LazyControl.Core;

internal sealed class Sharing : IDisposable
{
    private readonly DeviceProfileStore _profiles;
    private readonly ClipboardSharing _clipboard;
    private readonly PcManager _manager;
    private readonly ManagedPc _managed;

    public Sharing(IPcPort port, DeviceProfileStore profiles, Action<string> say)
    {
        _profiles = profiles;
        _clipboard = new(port, profiles);
        _clipboard.Arrived += (content, _) => say($"copied {content.Type} {Convert.ToHexStringLower(content.Bytes)}");
        _clipboard.Notice += notice => say($"notice {notice}");
        _manager = new(port, profiles, new(() => [], (_, _, _, _) => Task.CompletedTask, TimeProvider.System), TimeProvider.System);
        _manager.Notice += notice => say($"notice {notice}");
        _manager.Changed += () =>
        {
            foreach (var device in port.Devices)
                if (_manager.For(device.Address)?.State is { } state) say($"state {state.Allowed} {state.Battery} {state.Charging} {state.Ringing}");
        };
        _managed = new(port, profiles, new StillMachine(say), TimeProvider.System);
    }

    public void Run(string[] words)
    {
        switch (words)
        {
            case ["clipboard", var on]:
                _clipboard.SetOn(on == "1");
                break;
            case ["manage", var on]:
                _manager.SetOn(on == "1");
                _managed.SetOn(on == "1");
                break;
            case ["copy", var hex]:
                _clipboard.Copied(ClipboardContent.Read(new(PcMessageType.Text, Convert.FromHexString(hex))));
                break;
            case ["permit", var id, var name, var on]:
                _profiles.Update(DeviceProfile.PcAddress(id), profile => name switch
                {
                    "receivesClipboard" => profile?.WithReceivesClipboard(on == "1"),
                    "sendsClipboard" => profile?.WithSendsClipboard(on == "1"),
                    "managesThisPc" => profile?.WithManagesThisPc(on == "1"),
                    _ => null
                });
                break;
            case ["ring" or "stopRing", var id]:
                _manager.Send(DeviceProfile.PcAddress(id), ManageCommand.ActionOf(words[0])!.Value);
                break;
        }
    }

    public void Dispose()
    {
        _clipboard.Dispose();
        _manager.Dispose();
        _managed.Dispose();
    }

    private sealed class StillMachine(Action<string> say) : IPcMachine
    {
        private int _volume = 45;
        private bool _isMuted;

        public MachineStatus Read() => new(72, true, _volume, _isMuted, true, []);

        public MachineOutput? ReadOutput(string? id = null) => new("speakers", _volume, _isMuted);

        public void SetVolume(int volume, string? output = null)
        {
            _volume = volume;
            say($"machine volume {volume}");
        }

        public void SetMuted(bool muted, string? output = null)
        {
            _isMuted = muted;
            say($"machine muted {muted}");
        }

        public void StartTone() => say("machine tone");

        public void StopTone() => say("machine silence");

        public void Lock() => say("machine lock");

        public void Sleep() => say("machine sleep");

        public void EndWindows(CountdownKind kind) => say($"machine {kind}");
    }
}
