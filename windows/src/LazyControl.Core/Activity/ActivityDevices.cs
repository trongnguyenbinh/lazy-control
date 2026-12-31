namespace LazyControl.Core;

public sealed class ActivityDevices(DeviceProfileStore profiles)
{
    private readonly object _gate = new();
    private readonly List<string> _addresses = [];

    public ActivityDevice Of(string address)
    {
        var device = profiles.DeviceOf(address);
        return new(NumberOf(device?.Address ?? address), device is { HasName: true } ? device.Name : "");
    }

    public string? AddressOf(int number)
    {
        lock (_gate) return number < 1 || number > _addresses.Count ? null : _addresses[number - 1];
    }

    public int NowOf(int number)
    {
        string address;
        lock (_gate)
        {
            if (number < 1 || number > _addresses.Count) return number;
            address = _addresses[number - 1];
        }
        return profiles.DeviceOf(address) is { } device ? NumberOf(device.Address) : number;
    }

    private int NumberOf(string address)
    {
        lock (_gate)
        {
            if (!_addresses.Contains(address)) _addresses.Add(address);
            return _addresses.IndexOf(address) + 1;
        }
    }
}
