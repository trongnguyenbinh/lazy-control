using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneRemoteSampleTests : IDisposable
{
    private const string Phone = "pc:phone";
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;
    private static readonly Dictionary<string, string[]> Played = new()
    {
        ["enter without an edge"] = [],
        ["report move 12 left, 3 down"] = ["move 488 503"],
        ["report left button down"] = ["Left down", "Left up"],
        ["report right button down"] = ["Right down", "Right up"],
        ["report no button"] = [],
        ["report wheel 1 step up"] = ["wheel 1"],
        ["report wheel 2 steps down"] = ["wheel -2"],
        ["report wheel 1 step right"] = ["pan 1"],
        ["report no key"] = [],
        ["report Esc"] = ["key 1 down", "key 1 up"],
        ["report Enter"] = ["key 1c down", "key 1c up"],
        ["report Backspace"] = ["key e down", "key e up"],
        ["report Alt+Tab"] = ["key 38 down", "key f down", "key f up", "key 38 up"],
        ["report Windows key"] = ["key 1005b down", "key 1005b up"],
        ["report Ctrl+V"] = ["key 1d down", "vk 56 down", "vk 56 up", "key 1d up"],
        ["report Ctrl+Z"] = ["key 1d down", "vk 5a down", "vk 5a up", "key 1d up"],
        ["report next slide, Right arrow"] = ["key 1004d down", "key 1004d up"],
        ["report previous slide, Left arrow"] = ["key 1004b down", "key 1004b up"],
        ["report start of a presentation, F5"] = ["key 3f down", "key 3f up"],
        ["report start of a presentation, Ctrl+F5"] = ["key 1d down", "key 3f down", "key 3f up", "key 1d up"],
        ["report black screen, B"] = ["vk 42 down", "vk 42 up"],
        ["report play or pause"] = ["media b3 down", "media b3 up"],
        ["report no media key"] = [],
        ["write a word of a phone"] = ["text tiếng "],
        ["write an emoji"] = ["text \U0001F44D"],
        ["write two lines"] = ["text a", "key 2a down", "key 1c down", "key 1c up", "key 2a up", "text b"]
    };
    private readonly TestFolder _folder = new();
    private readonly FakePort _port = new();
    private readonly RecordingPlayer _player = new();
    private readonly DeviceProfileStore _profiles;
    private readonly RemoteControl _remote;

    public PhoneRemoteSampleTests()
    {
        _profiles = _folder.Profiles();
        _profiles.Save(new DeviceProfile(Phone, "Phone") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
        _remote = new(_port, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), _player, _ => true);
    }

    public static TheoryData<string> Messages => Names("remoteMessages");
    public static TheoryData<string> Typing => Names("remoteTyping");

    public void Dispose()
    {
        _remote.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void EachSampleOfAPhoneHasWhatIsPlayed() => Assert.Equal(
        Samples.GetProperty("remoteMessages").EnumerateArray().Where(sample => sample.GetProperty("type").GetByte() != 27)
            .Select(sample => sample.GetProperty("name").GetString()!).Order(), Played.Keys.Order());

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task EachMessageIsReadWrittenAndPlayed(string name)
    {
        var sample = Find("remoteMessages", name);
        var message = Convert.FromHexString(sample.GetProperty("message").GetString()!);
        var content = Convert.FromHexString(sample.GetProperty("content").GetString()!);
        var read = await PcMessage.ReadAsync(new MemoryStream(message), CancellationToken.None);
        Assert.Equal(sample.GetProperty("type").GetByte(), (byte)read.Type);
        Assert.Equal(content, read.Content);
        Assert.Equal(message, PcMessage.Pack(read.Type, content));
        if (read.Type == PcMessageType.ControlState)
        {
            await TellsAsync(Encoding.UTF8.GetString(content));
            return;
        }
        await EnterAsync();
        if (read.Type != PcMessageType.Enter) _port.Receive(Phone, read.Type, read.Content);
        await LeaveAsync();
        Assert.Equal(Played[name], _player.Calls);
    }

    [Theory]
    [MemberData(nameof(Typing))]
    public async Task EachStepOfTypingLeavesTheTextOfThePhone(string name)
    {
        await EnterAsync();
        var played = 0;
        foreach (var step in Find("remoteTyping", name).GetProperty("steps").EnumerateArray())
        {
            foreach (var hex in step.GetProperty("messages").EnumerateArray())
            {
                var read = await PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(hex.GetString()!)), CancellationToken.None);
                _port.Receive(Phone, read.Type, read.Content);
                played++;
            }
            await Limits.Until(() => _player.Calls.Count == played);
            var text = step.GetProperty("text").GetString()!;
            var shown = Shown();
            Assert.StartsWith(shown, text.Normalize(NormalizationForm.FormC));
            Assert.True(shown.Length >= text[..step.GetProperty("finished").GetInt32()].Normalize(NormalizationForm.FormC).Length);
        }
        await LeaveAsync();
        Assert.Empty(_player.Held());
    }

    [Theory]
    [InlineData("remoteMessages")]
    [InlineData("remoteTyping")]
    public async Task TheSamplesGoThroughARealSession(string field)
    {
        var port = new PcPort();
        var name = $"LazyControl.Tests.{Guid.NewGuid():N}";
        var phoneName = $"LazyControl.Tests.{Guid.NewGuid():N}";
        try
        {
            using var identity = PcIdentity.Open(Path.Combine(_folder.Path, "pc.cer"), name);
            using var phoneIdentity = PcIdentity.Open(Path.Combine(_folder.Path, "phone.cer"), phoneName);
            var profiles = _folder.Profiles("network.json");
            using var remote = new RemoteControl(port, profiles, () => new([new("One", 0, 0, 1920, 1080)]), _player, _ => true);
            using var network = new PcNetwork(identity, "Desk", profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false });
            port.Use(network);
            network.Start();
            using var phone = new PhonePeer(phoneIdentity, network.Port, "phone");
            profiles.Save(new DeviceProfile(phone.Address, "Phone") { Approved = true, Kind = DeviceKind.Phone, ControlsThisPc = true });
            await phone.ConnectAsync();
            await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.ControlState));
            Assert.Equal("""{"state":"ready","typing":true}""", Encoding.UTF8.GetString(phone.Heard.First(message => message.Type == PcMessageType.ControlState).Content));
            await phone.SendJsonAsync(PcMessageType.Enter, """{"fraction":0}""");
            await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.EnterReply));
            Assert.Equal([1], phone.Heard.Single(message => message.Type == PcMessageType.EnterReply).Content);
            foreach (var hex in FramesOf(field))
            {
                var read = await PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(hex)), CancellationToken.None);
                if (read.Type is PcMessageType.Report or PcMessageType.Write) await phone.SendAsync("", read.Type, read.Content);
            }
            await phone.SendAsync("", PcMessageType.Leave, default);
            await Limits.Until(() => remote.Controller is null);
            Assert.Empty(_player.Held());
            Assert.Contains("tiếng ", _player.Typed);
            Assert.Single(port.Devices);
        }
        finally
        {
            port.Use(null);
            foreach (var key in new[] { name, phoneName })
                if (CngKey.Exists(key)) CngKey.Open(key).Delete();
        }
    }

    private static IEnumerable<string> FramesOf(string field) => field == "remoteMessages"
        ? Samples.GetProperty(field).EnumerateArray().Select(sample => sample.GetProperty("message").GetString()!)
        : Samples.GetProperty(field).EnumerateArray().SelectMany(sample => sample.GetProperty("steps").EnumerateArray())
            .SelectMany(step => step.GetProperty("messages").EnumerateArray()).Select(hex => hex.GetString()!);

    private string Shown()
    {
        var shown = "";
        foreach (var call in _player.Calls)
        {
            if (call.StartsWith("text ", StringComparison.Ordinal)) shown += call[5..];
            else if (call == "key e down") shown = shown[..System.Globalization.StringInfo.ParseCombiningCharacters(shown)[^1]];
        }
        return shown;
    }

    private async Task TellsAsync(string state)
    {
        if (state.Contains("off")) _profiles.Update(Phone, saved => saved!.WithControlsThisPc(false));
        if (state.Contains("locked")) _remote.SetLocked(true);
        _port.Connect(Phone, 4);
        Assert.Equal((Phone, PcMessageType.ControlState, state), await _port.NextAsync());
    }

    private async Task EnterAsync()
    {
        await TellsAsync("""{"state":"ready","typing":true}""");
        _port.Receive(Phone, PcMessageType.Enter, Convert.FromHexString(Find("remoteMessages", "enter without an edge").GetProperty("content").GetString()!));
        Assert.Equal((Phone, PcMessageType.EnterReply, "\u0001"), await _port.NextAsync());
    }

    private async Task LeaveAsync()
    {
        _port.Receive(Phone, PcMessageType.Leave, "");
        await Limits.Until(() => _remote.Controller is null);
    }

    private static JsonElement Find(string field, string name) =>
        Samples.GetProperty(field).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    private static TheoryData<string> Names(string field) =>
        [.. Samples.GetProperty(field).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];
}
