using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Content;

public sealed class ContentNetworkTests : IClassFixture<TestKeys>, IDisposable
{
    private const string Ready = """{"photos":"ready"}""";
    private const string Off = """{"photos":"off"}""";
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;
    private readonly PcPort _port = new();
    private readonly DeviceProfileStore _profiles;
    private readonly ConcurrentQueue<(int Look, bool IsOpen)> _changes = [];
    private readonly ConcurrentQueue<PcMessage> _received = [];

    public ContentNetworkTests(TestKeys keys)
    {
        _keys = keys;
        _profiles = _folder.Profiles();
        _port.ContentChanged += (_, look, isOpen) => _changes.Enqueue((look, isOpen));
        _port.Received += (_, message) => _received.Enqueue(message);
    }

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QuestionsAndAnswersTravelWhicheverSideOpenedTheSession(bool isDialedByPc)
    {
        var phone = await ConnectAsync(isDialedByPc);
        var content = await LookAsync(phone, 1);
        await _port.SendAsync(phone.Address, PcMessageType.ContentAsk, new ContentAsk(1, ContentArea.Photos, 10).ToBytes());
        Assert.Equal(PcMessageType.ContentAsk, (await NextAsync(content)).Type);
        await SendJsonAsync(content, PcMessageType.ContentPage, """{"request":1,"items":[]}""");
        await Limits.Until(() => _received.Any(message => message.Type == PcMessageType.ContentPage));
        Assert.Equal([(1, true)], _changes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewLookReplacesTheConnectionAndA0EndsIt(bool isDialedByPc)
    {
        var phone = await ConnectAsync(isDialedByPc);
        var first = await LookAsync(phone, 1);
        var second = await LookAsync(phone, 2);
        await ClosesAsync(first);
        await BeginAsync(phone, 0);
        await ClosesAsync(second);
        await Limits.Until(() => _changes.LastOrDefault() == (2, false));
        Assert.Equal([(1, true), (2, true)], _changes.Where(change => change.IsOpen));
        Assert.Single(_port.Devices);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheConnectionClosesWhenNoAreaIsOpen(bool isDialedByPc)
    {
        var phone = await ConnectAsync(isDialedByPc);
        var content = await LookAsync(phone, 1);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, """{"photos":"locked"}""");
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Off);
        await ClosesAsync(content);
        await Limits.Until(() => _changes.Count == 2);
        Assert.Single(_port.Devices);
    }

    public static TheoryData<PcMessageType, string> NotAllowed => new()
    {
        { PcMessageType.ContentPage, """{"request":1,"items":[]}""" },
        { PcMessageType.ContentAsk, """{"request":1,"area":"photos","count":1}""" },
        { PcMessageType.ContentState, "{}" },
        { PcMessageType.Alive, "" },
        { PcMessageType.ContentDone, "[]" }
    };

    [Theory]
    [MemberData(nameof(NotAllowed))]
    public async Task AWrongMessageClosesOnlyThisConnection(PcMessageType type, string json)
    {
        var phone = await ConnectAsync(isDialedByPc: true);
        var content = await LookAsync(phone, 1);
        await SendJsonAsync(content, type, json);
        await ClosesAsync(content);
        using var again = await phone.AcceptContentAsync(1);
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task AThirdFailureStopsTheAttemptsUntilTheNextLook()
    {
        var phone = await ConnectAsync(isDialedByPc: true);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await BeginAsync(phone, 1);
        for (var attempt = 0; attempt < 3; attempt++) (await phone.AcceptContentAsync(1)).Dispose();
        await Assert.ThrowsAsync<TimeoutException>(() => phone.AcceptContentAsync(1).WaitAsync(TimeSpan.FromSeconds(1)));
        await BeginAsync(phone, 2);
        await phone.WaitingContentAsync(2);
    }

    [Fact]
    public async Task AConnectionThatStayedOpenResetsTheCount()
    {
        var phone = await ConnectAsync(isDialedByPc: true, steadyMs: 0);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await BeginAsync(phone, 1);
        for (var attempt = 0; attempt < 5; attempt++) (await phone.AcceptContentAsync(1)).Dispose();
    }

    [Fact]
    public async Task TheNextAttemptWaitsButANewLookDoesNot()
    {
        var phone = await ConnectAsync(isDialedByPc: true, retryMs: 60_000);
        (await LookAsync(phone, 1)).Dispose();
        await Limits.Until(() => _changes.Contains((1, false)));
        await LookAsync(phone, 2);
    }

    [Fact]
    public async Task ManyLooksInARowDoNotMakeThePcDialEachTime()
    {
        var phone = await ConnectAsync(isDialedByPc: true, gapMs: 60_000);
        await LookAsync(phone, 1);
        for (var look = 2; look <= 20; look++)
        {
            await SendJsonAsync(phone.Session, PcMessageType.ContentState, look % 2 == 0 ? Off : Ready);
            await BeginAsync(phone, look);
        }
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await Assert.ThrowsAsync<TimeoutException>(() => phone.AcceptContentAsync(20).WaitAsync(TimeSpan.FromSeconds(1)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(7)]
    public async Task ALookThatThePcDidNotBeginIsRefused(int look)
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await LookAsync(phone, 1);
        await Assert.ThrowsAnyAsync<IOException>(() => phone.OpenContentAsync(look));
        await BeginAsync(phone, 0);
        await Assert.ThrowsAnyAsync<IOException>(() => phone.OpenContentAsync(1));
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task AConnectionBeforeTheStateWaitsForIt()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await BeginAsync(phone, 1);
        var opening = phone.OpenContentAsync(1);
        await Task.Delay(100);
        Assert.False(opening.IsCompleted);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await opening.WaitAsync(Limits.Wait);
    }

    [Fact]
    public async Task AWaitingConnectionIsRefusedWhenTheLookChanges()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await BeginAsync(phone, 1);
        var opening = phone.OpenContentAsync(1);
        await Task.Delay(200);
        Assert.False(opening.IsCompleted);
        await BeginAsync(phone, 2);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await Assert.ThrowsAnyAsync<IOException>(() => opening);
        await phone.OpenContentAsync(2);
        Assert.DoesNotContain((1, true), _changes);
    }

    [Fact]
    public async Task AnAnswerForAnotherLookIsRefused()
    {
        var phone = await ConnectAsync(isDialedByPc: true);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await BeginAsync(phone, 1);
        await ClosesAsync(await phone.AcceptAsync("content", 1, answered: 2));
        Assert.Empty(_changes);
        await phone.AcceptContentAsync(1);
        await Limits.Until(() => _changes.Contains((1, true)));
    }

    [Fact]
    public async Task AnotherPairedDeviceAtTheSameAddressGetsNoHello()
    {
        var phone = await ConnectAsync(isDialedByPc: true);
        var other = Keep(_keys.Open(Path.Combine(_folder.Path, "Other.cer")));
        _profiles.Save(new DeviceProfile(DeviceProfile.PcAddress(other.Id), "Other") { Approved = true, Kind = DeviceKind.Phone });
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await BeginAsync(phone, 1);
        using (var channel = await phone.AcceptAsAsync(other)) await Assert.ThrowsAnyAsync<IOException>(() => NextAsync(channel));
        Assert.Empty(_changes);
        await phone.AcceptContentAsync(1);
    }

    [Fact]
    public async Task ASecondConnectionOfTheSameLookReplacesTheFirst()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        var first = await LookAsync(phone, 1);
        await phone.OpenContentAsync(1);
        await ClosesAsync(first);
        await Limits.Until(() => _changes.Count == 2);
        Assert.Equal([(1, true), (1, true)], _changes);
    }

    [Fact]
    public async Task AnotherSessionAndAnUnknownPurposeAreRefused()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await LookAsync(phone, 1);
        await Assert.ThrowsAnyAsync<IOException>(() => phone.OpenContentAsync(1, "00112233445566778899aabbccddeeff"));
        await Assert.ThrowsAnyAsync<IOException>(() => phone.OpenAsync("folders", null));
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task APcGetsNoLookAndItsMessagesAreIgnored()
    {
        var other = await ConnectAsync(isDialedByPc: false, kind: "pc");
        await SendJsonAsync(other.Session, PcMessageType.ContentState, Ready);
        await other.Session.SendAsync(PcMessageType.ContentOn, new byte[] { 1, 0, 0, 0 }, default);
        await Assert.ThrowsAnyAsync<IOException>(() => _port.SendAsync(other.Address, PcMessageType.ContentOn, new byte[] { 1, 0, 0, 0 }));
        await other.Session.SendAsync(PcMessageType.NoticesOn, new byte[] { 0 }, default);
        await Limits.Until(() => _received.Any(message => message.Type == PcMessageType.NoticesOn));
        Assert.DoesNotContain(_received, message => message.IsContent);
        Assert.Single(_port.Devices);
    }

    [Fact]
    public async Task ALookOfAPhoneIsIgnoredAndAnotherContentMessageEndsTheSession()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await phone.Session.SendAsync(PcMessageType.ContentOn, new byte[] { 1, 0, 0, 0 }, default);
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await Limits.Until(() => _received.Any(message => message.Type == PcMessageType.ContentState));
        Assert.DoesNotContain(_received, message => message.Type == PcMessageType.ContentOn);
        await SendJsonAsync(phone.Session, PcMessageType.ContentPage, """{"request":1,"items":[]}""");
        await Limits.Until(() => _port.Devices.Count == 0);
    }

    [Fact]
    public async Task TheEndOfTheSessionClosesTheConnection()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        var content = await LookAsync(phone, 1);
        phone.Session.Dispose();
        await ClosesAsync(content);
    }

    [Fact]
    public async Task AQuestionBeyondTheLimitIsNotSent()
    {
        var phone = await ConnectAsync(isDialedByPc: false);
        await Assert.ThrowsAnyAsync<IOException>(() => AskAsync(phone, 1));
        var content = await LookAsync(phone, 1);
        for (var request = 1; request <= 4; request++) await AskAsync(phone, request);
        await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(phone, 5));
        await SendJsonAsync(content, PcMessageType.ContentPage, """{"request":2,"items":[]}""");
        await Limits.Until(() => _received.Any(message => message.Type == PcMessageType.ContentPage));
        await AskAsync(phone, 5);
        for (var request = 1; request <= 5; request++) Assert.Equal(request, (await NextAsync(content)).AsContentAsk.Request);
    }

    private Task AskAsync(TestPhone phone, int request) =>
        _port.SendAsync(phone.Address, PcMessageType.ContentAsk, new ContentAsk(request, ContentArea.Photos, 1).ToBytes());

    private async Task<TestPhone> ConnectAsync(bool isDialedByPc, int retryMs = 200, int steadyMs = 10_000, int gapMs = 100, string kind = "phone")
    {
        var identity = Keep(_keys.Open(Path.Combine(_folder.Path, "Phone.cer")));
        var network = Keep(new PcNetwork(Keep(_keys.Open(Path.Combine(_folder.Path, "Desk.cer"))), "Desk", _profiles, new()
        {
            Bind = IPAddress.Loopback, Port = 0, Discover = false, SecondDialMs = 0, ContentRetryMs = retryMs, ContentSteadyMs = steadyMs, ContentGapMs = gapMs
        }));
        var phone = Keep(new TestPhone(identity, network.Port, kind));
        _profiles.Save(new DeviceProfile(phone.Address, "Phone") { Approved = true, Host = isDialedByPc ? $"127.0.0.1:{phone.Port}" : null });
        _port.Use(network);
        network.Start();
        await phone.BeginSessionAsync(isDialedByPc);
        await Limits.Until(() => _port.Devices.Count == 1);
        return phone;
    }

    private async Task<PcChannel> LookAsync(TestPhone phone, int look)
    {
        await SendJsonAsync(phone.Session, PcMessageType.ContentState, Ready);
        await BeginAsync(phone, look);
        var content = await phone.WaitingContentAsync(look);
        await Limits.Until(() => _changes.Contains((look, true)));
        return content;
    }

    private async Task BeginAsync(TestPhone phone, int look)
    {
        await _port.SendAsync(phone.Address, PcMessageType.ContentOn, PcMessage.Number(look));
        PcMessage message;
        do message = await NextAsync(phone.Session);
        while (message.Type != PcMessageType.ContentOn);
        Assert.Equal(look, message.AsContentOn);
    }

    private static Task<PcMessage> NextAsync(PcChannel channel) => channel.ReceiveAsync(default).WaitAsync(Limits.Wait);

    private static async Task ClosesAsync(PcChannel channel) => await Assert.ThrowsAnyAsync<IOException>(async () =>
    {
        while (true) await NextAsync(channel);
    });

    private static Task SendJsonAsync(PcChannel channel, PcMessageType type, string json) => channel.SendAsync(type, Encoding.UTF8.GetBytes(json), default);

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }

    private sealed class TestPhone : IDisposable
    {
        private readonly PcIdentity _identity;
        private readonly int _pcPort;
        private readonly string _kind;
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<PcChannel> _channels = [];
        private string _token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        private bool _isDialedByPc;

        public TestPhone(PcIdentity identity, int pcPort, string kind)
        {
            (_identity, _pcPort, _kind) = (identity, pcPort, kind);
            _listener.Start();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public string Address => DeviceProfile.PcAddress(_identity.Id);
        public PcChannel Session { get; private set; } = null!;

        public async Task BeginSessionAsync(bool isDialedByPc)
        {
            _isDialedByPc = isDialedByPc;
            Session = isDialedByPc ? await AcceptAsync("session") : await OpenAsync("session", null);
            if (isDialedByPc) await AcceptAsync("data");
            else await OpenAsync("data", null);
        }

        public Task<PcChannel> WaitingContentAsync(int look) => _isDialedByPc ? AcceptContentAsync(look) : OpenContentAsync(look);

        public Task<PcChannel> AcceptContentAsync(int look) => AcceptAsync("content", look);

        public Task<PcChannel> OpenContentAsync(int look, string? token = null) => OpenAsync("content", look, token);

        public async Task<PcChannel> OpenAsync(string purpose, int? look, string? token = null)
        {
            var channel = await PcChannel.ConnectAsync("127.0.0.1", _pcPort, _identity, default).WaitAsync(Limits.Wait);
            _channels.Add(channel);
            await channel.SendAsync(PcMessageType.Hello, Hello(purpose, look, token ?? _token), default);
            var answer = await channel.ReceiveHelloAsync(default).WaitAsync(Limits.Wait);
            Assert.Equal((token ?? _token, look), (answer.Session, answer.Look));
            return channel;
        }

        public void Dispose()
        {
            _listener.Dispose();
            foreach (var channel in _channels) channel.Dispose();
        }

        public async Task<PcChannel> AcceptAsAsync(PcIdentity identity)
        {
            using var timeout = new CancellationTokenSource(Limits.Wait);
            return await PcChannel.AcceptAsync(await _listener.AcceptTcpClientAsync(timeout.Token), identity, timeout.Token);
        }

        public async Task<PcChannel> AcceptAsync(string purpose, int? look = null, int? answered = null)
        {
            using var timeout = new CancellationTokenSource(Limits.Wait);
            var channel = await PcChannel.AcceptAsync(await _listener.AcceptTcpClientAsync(timeout.Token), _identity, timeout.Token);
            _channels.Add(channel);
            var hello = await channel.ReceiveHelloAsync(timeout.Token);
            Assert.Equal((purpose, look), (hello.Purpose.ToString().ToLowerInvariant(), hello.Look));
            if (purpose == "session") _token = hello.Session;
            Assert.Equal(_token, hello.Session);
            await channel.SendAsync(PcMessageType.Hello, Hello(purpose, answered ?? look, _token), timeout.Token);
            return channel;
        }

        private byte[] Hello(string purpose, int? look, string token) => PcJson.Write(new { version = 4, name = "Phone", purpose, session = token, kind = _kind, look });
    }
}
