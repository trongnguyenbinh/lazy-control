using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class PhoneNetworkTests : IClassFixture<TestKeys>, IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;
    private readonly PcPort _port = new();
    private readonly PcNetwork _network;
    private readonly DeviceProfileStore _profiles;
    private readonly FileSharing _files;
    private readonly RemoteControl _remote;
    private readonly ClipboardSharing _clipboard;
    private readonly PcManager _manager;
    private readonly PcEntrance _entrance;
    private readonly FakeMachine _machine = new();
    private readonly ConcurrentQueue<StatusMessage> _notices = [];
    private readonly ConcurrentQueue<ClipboardContent> _copied = [];
    private readonly ConcurrentQueue<RemoteFiles> _copies = [];

    public PhoneNetworkTests(TestKeys keys)
    {
        _keys = keys;
        _profiles = _folder.Profiles();
        _files = Keep(new FileSharing(_port, _profiles, () => Folder("desk")));
        _files.CopyArrived += _copies.Enqueue;
        _remote = Keep(new RemoteControl(_port, _profiles, () => new([new("One", 0, 0, 1920, 1080)]), new StillPlayer(), _ => true));
        _clipboard = Keep(new ClipboardSharing(_port, _profiles));
        _clipboard.Arrived += (content, _) => _copied.Enqueue(content);
        _clipboard.SetOn(true);
        Keep(new ManagedPc(_port, _profiles, _machine, TimeProvider.System)).SetOn(true);
        _manager = Keep(new PcManager(_port, _profiles, new FakeWake(TimeProvider.System).Sender, TimeProvider.System));
        _manager.Notice += _notices.Enqueue;
        _manager.SetOn(true);
        _entrance = new(_port);
        _files.SetOn(true);
        _network = Keep(new PcNetwork(Identity("Desk"), "Desk", _profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false }));
        _network.Notice += _notices.Enqueue;
        _port.Use(_network);
        _network.Start();
    }

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Fact]
    public async Task TheKindIsStoredAndUpdatedAtEachSession()
    {
        var identity = Identity("Phone");
        var phone = await ConnectAsync(identity, "phone");
        Assert.True(_profiles.For(phone.Address) is { IsPhone: true, ControlsThisPc: false, ManagesThisPc: false, SendsClipboard: false, Edge: ScreenEdge.Left, SendsFiles: true });
        Assert.True(_folder.Profiles().For(phone.Address)!.IsPhone);
        phone.Dispose();
        await Limits.Until(() => _port.Devices.Count == 0);
        phone = await ConnectAsync(identity, "tablet", isNew: false);
        Assert.False(_profiles.For(phone.Address)!.IsPhone);
    }

    [Fact]
    public async Task APhoneGetsNothingThatIsOnlyForPcs()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await Limits.Until(() => _files.Receivers.Count == 1);
        Assert.False(_clipboard.HasReceiver);
        _clipboard.Copied(ClipboardContent.OfText("secret")!);
        _files.Copied([Write("copied.txt", "secret")]);
        _manager.Send(phone.Address, ManageAction.Mute);
        foreach (var (type, content) in new (PcMessageType, byte[])[]
                 {
                     (PcMessageType.Enter, """{"fraction":0.5}"""u8.ToArray()),
                     (PcMessageType.Place, [0]),
                     (PcMessageType.Share, """{"state":"off"}"""u8.ToArray()),
                     (PcMessageType.Text, "secret"u8.ToArray()),
                     (PcMessageType.Picture, [1]),
                     (PcMessageType.Offer, Offer("copy")),
                     (PcMessageType.Offer, Offer("drag"))
                 })
            await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(phone.Address, type, content));
        await Assert.ThrowsAnyAsync<IOException>(() => _entrance.EnterAsync(phone.Address, ScreenEdge.Left, 0.5));
        await _port.SendAsync(phone.Address, PcMessageType.FilesOn, new byte[] { 1 });
        await Limits.Until(() => phone.Heard.Count(message => message.Type == PcMessageType.FilesOn) >= 2);
        await Task.Delay(100);
        Assert.DoesNotContain(phone.Heard, message => message.Type is not (PcMessageType.FilesOn or PcMessageType.ManageState or PcMessageType.ClipboardOn
            or PcMessageType.ControlState));
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task EnterOfAPhoneIsAnsweredWith0AndTheRestIsIgnored()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await phone.SendJsonAsync(PcMessageType.Enter, """{"fraction":0.5}""");
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.EnterReply));
        Assert.Equal([0], phone.Heard.Single(message => message.Type == PcMessageType.EnterReply).Content);
        Assert.Null(_remote.Controller);

        _profiles.Update(phone.Address, saved => saved!.Unplaced());
        await phone.SendAsync("", PcMessageType.Place, new byte[] { 0 });
        await phone.SendJsonAsync(PcMessageType.Share, """{"state":"off"}""");
        await phone.SendAsync("", PcMessageType.Text, "hello"u8.ToArray());
        await phone.SendAsync("", PcMessageType.Picture, new byte[] { 1 });
        await phone.SendAsync("", PcMessageType.Offer, Offer("copy"));
        await phone.SendAsync("", PcMessageType.Offer, Offer("drag"));
        await phone.SendJsonAsync(PcMessageType.Enter, """{"fraction":0.5}""");
        await Limits.Until(() => phone.Heard.Count(message => message.Type == PcMessageType.EnterReply) == 2);
        await Task.Delay(100);
        Assert.DoesNotContain(phone.Heard, message => message.Type is PcMessageType.OfferState);
        Assert.Null(_profiles.For(phone.Address)!.Edge);
        Assert.Empty(_copied);
        Assert.Empty(_copies);
        Assert.Empty(_machine.Calls);
        Assert.DoesNotContain(_notices, notice => notice.Id == MessageId.LinkFailed);
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task TheClipboardGoesBothWays()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await Limits.Until(() => LastFlag(phone) == 0);
        _profiles.Update(phone.Address, saved => saved!.WithSendsClipboard(true).WithReceivesClipboard(true));
        await Limits.Until(() => LastFlag(phone) == 1);
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(phone.Address, PcMessageType.Text, "early"u8.ToArray()));

        await phone.SendAsync("", PcMessageType.ClipboardOn, new byte[] { 1 });
        await Limits.Until(() => _clipboard.HasReceiver);
        _clipboard.Copied(ClipboardContent.OfText("from the PC")!);
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.Text));
        Assert.Equal("from the PC", Encoding.UTF8.GetString(phone.Heard.Single(message => message.Type == PcMessageType.Text).Content));
        _clipboard.Copied(ClipboardContent.OfPicture(Pixel)!);
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.Picture));

        await phone.SendAsync("", PcMessageType.Text, "from the phone"u8.ToArray());
        await phone.SendAsync("", PcMessageType.Picture, Pixel);
        await Limits.Until(() => _copied.Count == 2);
        Assert.Equal("from the phone", _copied.First().Text);
        Assert.Equal(Pixel, _copied.Last().Bytes);

        await phone.SendAsync("", PcMessageType.ClipboardOn, new byte[] { 0 });
        await Limits.Until(() => !_clipboard.HasReceiver);
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(phone.Address, PcMessageType.Text, "late"u8.ToArray()));
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task ANewSessionForgetsThatThePhoneTookTheClipboard()
    {
        var identity = Identity("Phone");
        var phone = await ConnectAsync(identity, "phone");
        _profiles.Update(phone.Address, saved => saved!.WithReceivesClipboard(true));
        await phone.SendAsync("", PcMessageType.ClipboardOn, new byte[] { 1 });
        await Limits.Until(() => _clipboard.HasReceiver);
        phone.Dispose();
        await Limits.Until(() => _port.Devices.Count == 0);
        phone = await ConnectAsync(identity, "phone", isNew: false);
        Assert.False(_clipboard.HasReceiver);
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(phone.Address, PcMessageType.Text, "secret"u8.ToArray()));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task InvalidContentClosesTheSessionOnlyWhenItIsTaken(bool isTaken, int devices)
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        _profiles.Update(phone.Address, saved => saved!.WithSendsClipboard(isTaken));
        await phone.SendAsync("", PcMessageType.Picture, new byte[] { 1 });
        if (isTaken) await Limits.Until(() => _port.Devices.Count == 0);
        else await Task.Delay(200);
        Assert.Equal(devices, _port.Devices.Count);
        Assert.Empty(_copied);
    }

    [Fact]
    public async Task ClipboardOnBetweenPcsIsIgnoredAndNotSent()
    {
        var pc = await ConnectAsync(Identity("Laptop"), "pc");
        await pc.SendAsync("", PcMessageType.ClipboardOn, new byte[] { 0 });
        _clipboard.Copied(ClipboardContent.OfText("shared")!);
        await Limits.Until(() => pc.Heard.Any(message => message.Type == PcMessageType.Text));
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(pc.Address, PcMessageType.ClipboardOn, new byte[] { 1 }));
        Assert.DoesNotContain(pc.Heard, message => message.Type == PcMessageType.ClipboardOn);
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task AnInvalidClipboardOnClosesTheSession()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await phone.SendAsync("", PcMessageType.ClipboardOn, new byte[] { 2 });
        await Limits.Until(() => _port.Devices.Count == 0);
    }

    [Fact]
    public async Task APhoneManagesThisPcOnlyWithThePermission()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await phone.SendJsonAsync(PcMessageType.Manage, """{"request":1,"action":"mute"}""");
        await Limits.Until(() => Replies(phone).Length == 1);
        Assert.Equal("""{"request":1,"result":"refused","reason":"notAllowed"}""", Replies(phone)[0]);
        Assert.Empty(_machine.Calls);

        _profiles.Update(phone.Address, saved => saved!.WithManagesThisPc(true));
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.ManageState && message.AsManageState is { Allowed: true, Volume: 45 }));
        await phone.SendJsonAsync(PcMessageType.Manage, """{"request":2,"action":"mute"}""");
        await Limits.Until(() => Replies(phone).Length == 2);
        Assert.Equal("""{"request":2,"result":"accepted"}""", Replies(phone)[1]);
        await Limits.Until(() => _machine.Calls.Contains("muted True"));
    }

    [Fact]
    public async Task ACountdownFromAPhoneIsCancelledOrEndsWithItsSession()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        _profiles.Update(phone.Address, saved => saved!.WithManagesThisPc(true));
        using var alive = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        var isSilent = false;
        _ = Task.Run(async () =>
        {
            while (await alive.WaitForNextTickAsync())
                if (!Volatile.Read(ref isSilent)) _ = phone.SendAsync("", PcMessageType.Alive).ContinueWith(sent => sent.Exception);
        });
        await phone.SendJsonAsync(PcMessageType.Manage, """{"request":1,"action":"restart"}""");
        await Limits.Until(() => Replies(phone).Length == 1);
        await Task.Delay(1300);
        await phone.SendJsonAsync(PcMessageType.Manage, """{"request":2,"action":"cancel"}""");
        await Limits.Until(() => Replies(phone).Length == 3);
        Assert.Contains("""{"request":1,"result":"cancelled"}""", Replies(phone));
        await phone.SendJsonAsync(PcMessageType.Manage, """{"request":3,"action":"shutDown"}""");
        await Limits.Until(() => Replies(phone).Length == 4);
        Volatile.Write(ref isSilent, true);
        await Limits.Until(() => _port.Devices.Count == 0, 3);
        await Task.Delay(100);
        Assert.Empty(_machine.Calls);
    }

    [Fact]
    public async Task ThePcSeesTheBatteryAndRingsThePhone()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        await phone.SendJsonAsync(PcMessageType.ManageState, """{"allowed":true,"battery":64,"charging":false,"canSleep":false,"locked":false,"ringing":false,"wake":[]}""");
        await Limits.Until(() => _manager.For(phone.Address)?.State is { Allowed: true, Battery: 64 });
        _manager.Send(phone.Address, ManageAction.Lock);
        _manager.Send(phone.Address, ManageAction.Ring);
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.Manage));
        Assert.Equal("""{"request":1,"action":"ring"}""", Encoding.UTF8.GetString(phone.Heard.Single(message => message.Type == PcMessageType.Manage).Content));
        await phone.SendJsonAsync(PcMessageType.ManageReply, """{"request":1,"result":"refused","reason":"unavailable"}""");
        await Limits.Until(() => _notices.Contains(new(MessageId.PhoneCannotRing, "Phone")));
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task FilesGoBothWaysAndPauseAndResumeWork()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone", connects: false);
        var profiles = _folder.Profiles("phone.json");
        profiles.Save(new DeviceProfile(DeviceProfile.PcAddress(_network.Id), "Desk") { Approved = true, SendsFiles = true, ReceivesFiles = true });
        var there = Keep(new FileSharing(phone, profiles, () => Folder("phone")));
        there.SetOn(true);
        await phone.ConnectAsync();
        await Limits.Until(() => _files.Receivers.Count == 1 && there.Receivers.Count == 1);

        Assert.True(_files.Send(phone.Address, [Write("report.txt", "from the PC")]));
        await Limits.Until(() => Arrived("phone", "report.txt") == "from the PC");
        Assert.True(there.Send(phone.PcAddress, [Write("photo.txt", "from the phone")]));
        await Limits.Until(() => Arrived("desk", "photo.txt") == "from the phone");

        Assert.True(_files.Shelve([Write("shelf.txt", "on the shelf")]));
        await Limits.Until(() => there.Shelf.Count == 1);
        there.Fetch(there.Shelf[0].Number);
        await Limits.Until(() => Arrived("phone", "shelf.txt") == "on the shelf");
        Assert.True(there.Shelve([Write("other.txt", "from its shelf")]));
        await Limits.Until(() => _files.Shelf.Any(entry => entry.Address == phone.Address));
        _files.Fetch(_files.Shelf.First(entry => entry.Address == phone.Address).Number);
        await Limits.Until(() => Arrived("desk", "other.txt") == "from its shelf");

        Assert.True(_files.Send(phone.Address, [Write("big.txt", new string('x', 100_000_000))]));
        var number = _files.Exchanges[0].Number;
        _files.Pause(number, true);
        await Limits.Until(() => there.Exchanges[0] is { Name: "big.txt", State: FileExchangeState.Paused });
        await Task.Delay(200);
        Assert.Equal(FileExchangeState.Paused, _files.Exchanges[0].State);
        _files.Pause(number, false);
        await Limits.Until(() => _files.Exchanges[0].State == FileExchangeState.Done, 20);
        Assert.Equal(100_000_000, Directory.EnumerateFiles(Folder("phone"), "big.txt", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length));
    }

    [Fact]
    public async Task EnterOfAPhoneIsRefusedAlsoWhenTheProfileSaysPc()
    {
        var phone = await ConnectAsync(Identity("Phone"), "phone");
        _profiles.Update(phone.Address, saved => saved! with { Kind = DeviceKind.Pc, ControlsThisPc = true });
        await phone.SendJsonAsync(PcMessageType.Enter, """{"fraction":0.5}""");
        await Limits.Until(() => phone.Heard.Any(message => message.Type == PcMessageType.EnterReply));
        Assert.Equal([0], phone.Heard.Single(message => message.Type == PcMessageType.EnterReply).Content);
        Assert.Null(_remote.Controller);
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task AReplacedSessionDoesNotSaveItsKind()
    {
        var identity = Identity("Phone");
        var older = Keep(new PhonePeer(identity, _network.Port, "tablet"));
        var newer = Keep(new PhonePeer(identity, _network.Port, "phone"));
        _profiles.Save(new DeviceProfile(older.Address, "Phone") { Approved = true, Kind = DeviceKind.Phone });
        var kinds = new ConcurrentQueue<DeviceKind>();
        _profiles.Changed += () => kinds.Enqueue(_profiles.For(older.Address)!.Kind);
        using var isHeld = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holding = Task.Run(() => _profiles.Update("pc:other", _ =>
        {
            isHeld.Set();
            release.Wait(TimeSpan.FromSeconds(60));
            return new("pc:other", "Other");
        }));
        Assert.True(isHeld.Wait(Limits.Wait));
        await older.ConnectAsync();
        await Task.Delay(100);
        await newer.ConnectAsync();
        release.Set();
        await holding;
        await Limits.Until(() => _port.Devices.Count == 1);
        await Task.Delay(100);
        Assert.DoesNotContain(DeviceKind.Pc, kinds);
        Assert.True(_profiles.For(older.Address)!.IsPhone);
    }

    [Fact]
    public async Task PairingStoresTheKind()
    {
        var identity = Identity("Phone");
        _network.Confirm = (_, _, _) => Task.FromResult(true);
        _network.PairingOpen = true;
        using var timeout = new CancellationTokenSource(Limits.Wait);
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", _network.Port, identity, timeout.Token);
        await channel.SendHelloAsync(new(4, "Phone", PcPurpose.Pair, "", DeviceKind.Phone), timeout.Token);
        await channel.ReceiveHelloAsync(timeout.Token);
        Assert.True(await new Pairing(channel, identity.Id, "Desk", (_, _, _) => Task.FromResult(true)).RunAsync(timeout.Token));
        await Limits.Until(() => _profiles.For(DeviceProfile.PcAddress(identity.Id)) is { IsPhone: true, Approved: true });
    }

    [Fact]
    public async Task ASessionThatThisPcOpensAlsoStoresTheKind()
    {
        var identity = Identity("Phone");
        var address = DeviceProfile.PcAddress(identity.Id);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        _profiles.Save(new DeviceProfile(address, "Phone")
        {
            Approved = true, ControlsThisPc = true, Host = $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}"
        });
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var purpose in new[] { PcPurpose.Session, PcPurpose.Data })
        {
            var channel = Keep(await PcChannel.AcceptAsync(await listener.AcceptTcpClientAsync(timeout.Token), identity, timeout.Token));
            var hello = await channel.ReceiveHelloAsync(timeout.Token);
            Assert.Equal((4, purpose, DeviceKind.Pc), (hello.Version, hello.Purpose, hello.Kind));
            await channel.SendHelloAsync(new(4, "Phone", purpose, hello.Session, DeviceKind.Phone), timeout.Token);
        }
        await Limits.Until(() => _port.Devices.Count == 1);
        Assert.True(_profiles.For(address) is { IsPhone: true, ControlsThisPc: false });
    }

    private async Task<PhonePeer> ConnectAsync(PcIdentity identity, string kind, bool isNew = true, bool connects = true)
    {
        var phone = Keep(new PhonePeer(identity, _network.Port, kind));
        if (isNew)
            _profiles.Save(new DeviceProfile(phone.Address, "Phone")
            {
                Approved = true, ControlsThisPc = true, SendsClipboard = true, ReceivesClipboard = true, SendsFiles = true, ReceivesFiles = true,
                ManagesThisPc = true, Monitor = "One", Edge = ScreenEdge.Left
            });
        if (!connects) return phone;
        await phone.ConnectAsync();
        await Limits.Until(() => _port.Devices.Count == 1);
        await phone.SendAsync("", PcMessageType.FilesOn, new byte[] { 1 });
        await phone.SendJsonAsync(PcMessageType.ManageState, """{"allowed":false}""");
        return phone;
    }

    private static readonly byte[] Pixel = Convert.FromHexString(
        "89504e470d0a1a0a0000000d4948445200000001000000010802000000907753de0000000c49444154789c63f8cfc0000003010100c9fe92ef0000000049454e44ae426082");

    private static int? LastFlag(PhonePeer phone) => phone.Heard.LastOrDefault(message => message.Type == PcMessageType.ClipboardOn).Content?[0];

    private static string[] Replies(PhonePeer phone) =>
        phone.Heard.Where(message => message.Type == PcMessageType.ManageReply).Select(message => Encoding.UTF8.GetString(message.Content)).ToArray();

    private static byte[] Offer(string kind) =>
        Encoding.UTF8.GetBytes("{\"id\":\"00112233445566778899aabbccddeeff\",\"kind\":\"" + kind + "\",\"count\":1,\"name\":\"a.txt\",\"again\":false}");

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_folder.Path, name)).FullName;

    private string Write(string name, string text)
    {
        var path = Path.Combine(Folder("source"), name);
        File.WriteAllText(path, text);
        return path;
    }

    private string? Arrived(string folder, string name)
    {
        try
        {
            return Directory.EnumerateFiles(Folder(folder), name, SearchOption.AllDirectories).Select(File.ReadAllText).FirstOrDefault();
        }
        catch (IOException)
        {
            return null;
        }
    }

    private PcIdentity Identity(string name) => Keep(_keys.Open(Path.Combine(_folder.Path, $"{name}.cer")));

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private sealed class StillPlayer : IInputPlayer
    {
        public (int X, int Y) Cursor => (0, 0);
        public bool IsBlocked => false;
        public int RepeatDelayMs => 500;
        public int RepeatIntervalMs => 30;
        public void MoveTo(int x, int y) { }
        public void Button(MouseButtons button, bool down) { }
        public void Wheel(int notches, bool horizontal) { }
        public void Key(int keyId, bool down) { }
        public void Media(int virtualKey, bool down) { }
        public void VirtualKey(int virtualKey, bool down) { }
        public void Text(string text) { }
    }
}
