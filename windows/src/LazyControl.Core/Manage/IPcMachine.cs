namespace LazyControl.Core;

public sealed record MachineStatus(int? Battery, bool? Charging, int? Volume, bool? Muted, bool CanSleep, IReadOnlyList<string> Wake)
{
    public static MachineStatus From(Func<MachineBattery?> readBattery, Func<MachineOutput?> readOutput, Func<bool> readCanSleep,
        Func<IReadOnlyList<string>> readWake)
    {
        var battery = TryRead(readBattery, null);
        var output = TryRead(readOutput, null);
        return new(battery?.Percent, battery?.IsCharging, output?.Volume, output?.Muted, TryRead(readCanSleep, false), TryRead(readWake, []));
    }

    private static T TryRead<T>(Func<T> read, T missing)
    {
        try
        {
            return read();
        }
        catch (Exception)
        {
            return missing;
        }
    }
}

public sealed record MachineBattery(int Percent, bool IsCharging);

public sealed record MachineOutput(string Id, int Volume, bool Muted);

public interface IPcMachine
{
    MachineStatus Read();
    MachineOutput? ReadOutput(string? id = null);
    void SetVolume(int volume, string? output = null);
    void SetMuted(bool muted, string? output = null);
    void StartTone();
    void StopTone();
    void Lock();
    void Sleep();
    void EndWindows(CountdownKind kind);
}
