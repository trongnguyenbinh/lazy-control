using LazyControl.Core;

namespace LazyControl;

public static class UiWay
{
    public static DeviceProfile Shown(KnownDevice device, string? target, DeviceProfile next) =>
        target is not null && device.Part(target) is { } inUse ? inUse : next;

    public static string LineKey(bool isActive, DeviceWay way) => (isActive, way == DeviceWay.Network) switch
    {
        (true, true) => "way.nowNetwork",
        (true, false) => "way.nowBluetooth",
        (false, true) => "way.nextNetwork",
        (false, false) => "way.nextBluetooth"
    };

    public static string ControllingKey(bool isJoined, DeviceWay? way) => (isJoined, way) switch
    {
        (true, DeviceWay.Network) => "pill.network",
        (true, DeviceWay.Bluetooth) => "pill.bluetooth",
        _ => "pill.device"
    };
}
