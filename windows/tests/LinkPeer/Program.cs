using System.Net;
using System.Security.Cryptography;
using System.Text;
using LazyControl.Core;

const string KeyPrefix = "LazyControl.LinkPeer.";

if (args is not [var action, var folder, var keyName] || !keyName.StartsWith(KeyPrefix, StringComparison.Ordinal))
{
    Console.Error.WriteLine("LinkPeer run|clean <folder> <LazyControl.LinkPeer.name>");
    return 1;
}

try
{
    if (action == "run") await new Peer(folder, keyName).RunAsync();
}
finally
{
    if (CngKey.Exists(keyName)) CngKey.Open(keyName).Delete();
}
return 0;

internal sealed class Peer(string folder, string keyName)
{
    private const int PreferredPort = 48610;
    private readonly DeviceProfileStore _profiles = new(Path.Combine(folder, "devices.json"));
    private readonly PcPort _port = new();
    private TaskCompletionSource<bool> _answer = new();
    private readonly Dictionary<int, FileExchangeState> _states = [];
    private int _phonePort;

    public async Task RunAsync()
    {
        using var identity = PcIdentity.Open(Path.Combine(folder, "identity.cer"), keyName);
        var network = Create(identity, 0);
        using var sharing = new FileSharing(_port, _profiles, () => folder);
        var entrance = new PcEntrance(_port);
        _port.Received += (_, message) => Say($"received {message.Type} {Convert.ToHexStringLower(message.Content)}");
        _port.Connected += (_, version) => Say($"connected {version}");
        _port.DevicesChanged += () => Say($"devices {_port.Devices.Count}");
        _profiles.Changed += KeepPort;
        sharing.Changed += () => SayStates(sharing);
        Use(network);
        Say($"ready {identity.Id} {network.Port}");
        Sharing? parts = null;
        Remote? remote = null;
        while (Console.ReadLine() is { } line && line != "quit")
        {
            var words = line.Split(' ');
            switch (words[0])
            {
                case "phone":
                    _phonePort = int.Parse(words[1]);
                    break;
                case "open":
                    network.PairingOpen = words[1] == "1";
                    break;
                case "pair":
                    _ = PairAsync(network, words[1]);
                    break;
                case "answer":
                    _answer.TrySetResult(words[1] == "1");
                    break;
                case "allow":
                    _profiles.Update(DeviceProfile.PcAddress(words[1]), profile => profile?.WithReceivesFiles(true).WithSendsFiles(true));
                    break;
                case "files":
                    sharing.SetOn(words[1] == "1");
                    break;
                case "enter":
                    _ = EnterAsync(entrance, DeviceProfile.PcAddress(words[1]));
                    break;
                case "send":
                    await SendAsync(DeviceProfile.PcAddress(words[1]), Enum.Parse<PcMessageType>(words[2]), Convert.FromHexString(words[3]));
                    break;
                case "offer":
                    var path = Path.Combine(folder, "sent.txt");
                    File.WriteAllText(path, "content");
                    Say($"offered {sharing.Send(DeviceProfile.PcAddress(words[1]), [path])}");
                    break;
                case "where":
                    Say($"folder {folder}");
                    break;
                case "big":
                    Say($"offered {sharing.Send(DeviceProfile.PcAddress(words[1]), [line.Split(' ', 3)[2]])}");
                    break;
                case "pause":
                    sharing.Pause(int.Parse(words[1]), words[2] == "1");
                    break;
                case "cancel":
                    sharing.Cancel(int.Parse(words[1]));
                    break;
                case "share":
                    parts ??= new(_port, _profiles, Say);
                    parts.Run(words[1..]);
                    break;
                case "remote":
                    remote ??= new(_port, _profiles, Say);
                    remote.Run(words[1..]);
                    break;
                case "restart":
                    var used = network.Port;
                    _port.Use(null);
                    network.Dispose();
                    network = Create(identity, used);
                    Use(network);
                    Say($"restarted {network.Port}");
                    break;
            }
        }
        remote?.Dispose();
        parts?.Dispose();
        _port.Use(null);
        network.Dispose();
    }

    private void SayStates(FileSharing sharing)
    {
        lock (_states)
        {
            foreach (var exchange in sharing.Exchanges)
            {
                if (_states.TryGetValue(exchange.Number, out var state) && state == exchange.State) continue;
                _states[exchange.Number] = exchange.State;
                Say($"exchange {exchange.Number} {exchange.State}");
            }
        }
    }

    private PcNetwork Create(PcIdentity identity, int port)
    {
        var network = new PcNetwork(identity, "Windows", _profiles, new() { Bind = IPAddress.Loopback, Port = port, Discover = false });
        network.Confirm = async (name, digits, cancellationToken) =>
        {
            _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Say($"digits {digits} {name}");
            return await _answer.Task.WaitAsync(cancellationToken);
        };
        network.PairingEnded += (result, _) => Say($"paired {result}");
        network.Notice += notice => Say($"notice {notice}");
        return network;
    }

    private void Use(PcNetwork network)
    {
        _port.Use(network);
        network.Start();
    }

    private void KeepPort()
    {
        foreach (var profile in _profiles.All().Where(profile => profile.Host is { } host && !host.Contains(':')))
            _profiles.Update(profile.Address, saved => saved! with { Host = $"{saved.Host}:{_phonePort}" });
    }

    private static async Task PairAsync(PcNetwork network, string address)
    {
        if (!PcNetwork.TryParseHost(address, out var host, out var port) || port == PreferredPort) throw new InvalidOperationException();
        Say($"paired {await network.PairAsync(host, port, null, default)}");
    }

    private static async Task EnterAsync(PcEntrance entrance, string address)
    {
        try
        {
            Say($"entered {await entrance.EnterAsync(address, ScreenEdge.Left, 0.5)}");
        }
        catch (IOException)
        {
            Say("refused Enter");
        }
        await entrance.LeaveAsync(address).ContinueWith(sent => sent.Exception, TaskScheduler.Default);
    }

    private async Task SendAsync(string address, PcMessageType type, byte[] content)
    {
        try
        {
            await _port.SendAsync(address, type, content);
            Say($"sent {type}");
        }
        catch (IOException)
        {
            Say($"refused {type}");
        }
    }

    private static void Say(string line)
    {
        lock (Console.Out)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }
    }
}
