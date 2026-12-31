namespace LazyControl.Core;

internal sealed class Ringing(IPcMachine machine)
{
    private const int LeastVolume = 50;
    private MachineOutput? _before;
    private int _ringingVolume;
    private bool _restoresVolume;
    private bool _restoresMute;

    private bool IsOnDefaultOutput => machine.ReadOutput() is { } output && output.Id == _before?.Id;

    public void Start()
    {
        var before = machine.ReadOutput() ?? throw new InvalidOperationException("There is no output.");
        _before = before;
        try
        {
            if (before.Muted)
            {
                _restoresMute = true;
                machine.SetMuted(false, before.Id);
            }
            if (before.Volume < LeastVolume)
            {
                _restoresVolume = true;
                machine.SetVolume(LeastVolume, before.Id);
            }
            _ringingVolume = machine.ReadOutput(before.Id)?.Volume ?? LeastVolume;
            machine.StartTone();
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void KeepVolume()
    {
        if (IsOnDefaultOutput) _restoresVolume = false;
    }

    public void KeepMute()
    {
        if (IsOnDefaultOutput) _restoresMute = false;
    }

    public void Stop()
    {
        try
        {
            machine.StopTone();
        }
        finally
        {
            Restore();
        }
    }

    private void Restore()
    {
        if (_before is not { } before || machine.ReadOutput(before.Id) is not { } now) return;
        try
        {
            if (_restoresVolume && now.Volume == _ringingVolume) machine.SetVolume(before.Volume, before.Id);
        }
        finally
        {
            if (_restoresMute && !now.Muted) machine.SetMuted(true, before.Id);
        }
    }
}
