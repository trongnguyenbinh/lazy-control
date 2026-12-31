using LazyControl.Core;
using LazyControl.Trial.Lan;

if (args is [LanCommand.Word, ..]) return await LanCommand.RunAsync(args[1..]);

var texts = Texts.For("en");
using var link = new BlePeripheral();
link.Faulted += message => Console.WriteLine(texts.Describe(message));
link.DevicesChanged += () =>
    Console.WriteLine("Connected: " + string.Join(", ", link.Devices.Select(d => $"{d.Name} [{d.Address}]")));
try
{
    await link.StartAsync();
}
catch (BluetoothUnavailableException error)
{
    Console.WriteLine(texts.Describe(error.Status));
    return 1;
}
catch (Exception error)
{
    Console.WriteLine($"Could not start: {error.Message}");
    return 1;
}

string? target = null;

Console.WriteLine("Open Bluetooth on the phone and choose this PC. Commands: use <address> | type <text> | move <x> <y> | click | wheel <n> | vol | corner | quit");
while (Console.ReadLine() is { } line && line != "quit")
{
    var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    var devices = link.Devices;
    if (words is ["use", var address])
    {
        target = address.ToUpperInvariant();
        Console.WriteLine($"Sending to {target}.");
    }
    if (target is not { } to)
    {
        Console.WriteLine("No device chosen. Run: use <address>");
        continue;
    }
    if (devices.All(device => device.Address != to))
    {
        Console.WriteLine($"{to} is not connected.");
        continue;
    }
    try
    {
        switch (words)
        {
            case ["use", _]:
                break;
            case ["type", _, ..]:
                foreach (var c in string.Join(' ', words[1..]))
                {
                    if (!KeyMap.TryMapChar(c, out var usage, out var modifiers)) continue;
                    await PressAsync(to, Hid.KeyboardId, Hid.Keyboard(modifiers, usage), Hid.Keyboard(Modifiers.None));
                }
                break;
            case ["move", var x, var y]:
                await link.SendAsync(to, Hid.MouseId, Hid.Mouse(MouseButtons.None, int.Parse(x), int.Parse(y)));
                break;
            case ["click"]:
                await PressAsync(to, Hid.MouseId, Hid.Mouse(MouseButtons.Left, 0, 0), Hid.Mouse(MouseButtons.None, 0, 0));
                break;
            case ["wheel", var notches]:
                await link.SendAsync(to, Hid.MouseId, Hid.Mouse(MouseButtons.None, 0, 0, int.Parse(notches)));
                break;
            case ["vol"]:
                await PressAsync(to, Hid.ConsumerId, Hid.Consumer(0x00E9), Hid.Consumer(0));
                break;
            case ["corner"]:
                for (var i = 0; i < 10; i++)
                {
                    await link.SendAsync(to, Hid.MouseId, Hid.Mouse(MouseButtons.None, -32767, -32767));
                    await Task.Delay(1000);
                    await link.SendAsync(to, Hid.MouseId, Hid.Mouse(MouseButtons.None, 300, 200));
                    await Task.Delay(1000);
                }
                break;
            default:
                Console.WriteLine("Unknown command.");
                break;
        }
    }
    catch (Exception error)
    {
        Console.WriteLine(error.Message);
    }
}
return 0;

async Task PressAsync(string address, byte reportId, byte[] press, byte[] release)
{
    try
    {
        await link.SendAsync(address, reportId, press);
    }
    finally
    {
        await link.SendAsync(address, reportId, release);
    }
}
