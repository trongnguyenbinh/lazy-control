using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class PcNetworkTests : IDisposable
{
    private const string Token = "00112233445566778899aabbccddeeff";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}");
    private readonly List<Pc> _pcs = [];

    public void Dispose()
    {
        foreach (var pc in _pcs) pc.Dispose();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [Fact]
    public void An_identity_stays_the_same_and_its_key_cannot_be_exported()
    {
        var pc = Add("A");
        using var again = PcIdentity.Open(pc.CertificatePath, pc.KeyName);

        Assert.Equal(pc.Identity.Id, again.Id);
        Assert.ThrowsAny<CryptographicException>(() => again.Certificate.GetECDsaPrivateKey()!.ExportParameters(true));
    }

    [Fact]
    public async Task Two_pcs_pair_with_the_same_digits_and_open_a_session()
    {
        var (a, b) = await PairAsync();

        Assert.Equal(a.Digits, b.Digits);
        Assert.Matches("^[0-9]{6}$", a.Digits);
        Assert.Equal("B", a.Profiles.For(b.Address)!.Name);
        await Connected(a, b);
    }

    [Fact]
    public async Task Pairing_gives_no_permission()
    {
        var (a, b) = await PairAsync();

        Assert.True(a.Profiles.For(b.Address) is { Approved: true, ControlsThisPc: false, SendsClipboard: false, ReceivesClipboard: false });
        Assert.True(b.Profiles.For(a.Address) is { Approved: true, ControlsThisPc: false, SendsClipboard: false, ReceivesClipboard: false });
    }

    [Fact]
    public async Task Messages_and_large_content_arrive_in_both_directions()
    {
        var (a, b) = await PairAsync();
        await Connected(a, b);
        var picture = RandomNumberGenerator.GetBytes(10_485_760);

        await a.Network.SendAsync(b.Address, PcMessageType.Place, new byte[] { 2 });
        await Until(() => TrySend(a, b, picture));
        await Until(() => TrySend(b, a, [1, 2, 3]));

        await Until(() => b.Received.Any(message => message.Type == PcMessageType.Place) && b.Received.Any(message => message.Type == PcMessageType.Picture)
            && a.Received.Any(message => message.Type == PcMessageType.Picture));
        Assert.Equal(picture, b.Received.First(message => message.Type == PcMessageType.Picture).Content);
        Assert.Equal([1, 2, 3], a.Received.First(message => message.Type == PcMessageType.Picture).Content);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_pc_that_restarts_is_connected_again(bool restartsLower)
    {
        var (a, b) = await PairAsync();
        await Connected(a, b);
        var (lower, higher) = string.CompareOrdinal(a.Identity.Id, b.Identity.Id) < 0 ? (a, b) : (b, a);
        var (restarted, other) = restartsLower ? (lower, higher) : (higher, lower);

        restarted.Stop();
        await Until(() => other.Network.Devices.Count == 0);
        restarted.Start();

        await Connected(a, b);
    }

    [Fact]
    public async Task One_session_stays_when_both_pcs_dial_at_once()
    {
        var (a, b) = await PairAsync(secondDialMs: 0);
        await Connected(a, b);
        await Task.Delay(1500);

        Assert.Single(a.Network.Devices);
        Assert.Single(b.Network.Devices);
        a.Received.Clear();
        b.Received.Clear();
        await a.Network.SendAsync(b.Address, PcMessageType.Leave);
        await b.Network.SendAsync(a.Address, PcMessageType.Leave);
        await Until(() => a.Received.Count == 1 && b.Received.Count == 1);
    }

    [Fact]
    public async Task Pairing_is_refused_while_the_page_is_closed()
    {
        var (a, b) = (Add("A"), Add("B"));

        Assert.Equal(PairingResult.Failed, await a.PairWith(b));
        Assert.Empty(b.Digits);
    }

    [Fact]
    public async Task Nothing_is_stored_when_one_user_cancels()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        b.Network.Confirm = (_, _, _) => Task.FromResult(false);

        Assert.NotEqual(PairingResult.Paired, await a.PairWith(b));
        Assert.Empty(a.Profiles.All());
        Assert.Empty(b.Profiles.All());
    }

    [Fact]
    public async Task The_question_ends_when_the_other_user_cancels()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        b.Network.Confirm = (_, _, _) => Task.FromResult(false);
        var closed = new TaskCompletionSource();
        a.Network.Confirm = async (_, _, ended) =>
        {
            await Task.Delay(Timeout.Infinite, ended).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            closed.TrySetResult();
            return false;
        };

        await a.PairWith(b);

        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task The_accepting_user_can_cancel_after_confirming()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        var ended = new ConcurrentQueue<(PairingResult, string)>();
        b.Network.PairingEnded += (result, name) => ended.Enqueue((result, name));
        var answer = new TaskCompletionSource<bool>();
        a.Network.Confirm = (_, _, _) => answer.Task;
        var pairing = a.PairWith(b);
        await Until(() => b.Digits != "");
        await Task.Delay(100);

        b.Network.CancelAcceptedPairing();
        await Until(() => !ended.IsEmpty);
        answer.TrySetResult(true);

        Assert.NotEqual(PairingResult.Paired, await pairing);
        Assert.Equal([(PairingResult.Cancelled, "A")], ended);
        Assert.Empty(a.Profiles.All());
        Assert.Empty(b.Profiles.All());
    }

    [Theory]
    [InlineData(true, PairingResult.Paired)]
    [InlineData(false, PairingResult.Failed)]
    public async Task The_accepting_pc_tells_how_pairing_ended(bool isConfirmed, PairingResult expected)
    {
        var (a, b) = (Add("A"), Add("B"));
        var ended = new ConcurrentQueue<(PairingResult, string)>();
        b.Network.PairingEnded += (result, name) => ended.Enqueue((result, name));
        await a.PairWith(b);
        Assert.Empty(ended);
        b.Network.PairingOpen = true;
        a.Network.Confirm = (_, _, _) => Task.FromResult(isConfirmed);

        await a.PairWith(b);

        await Until(() => !ended.IsEmpty);
        Assert.Equal([(expected, "A")], ended);
    }

    [Fact]
    public async Task Both_users_can_choose_each_other()
    {
        var (a, b) = (Add("A"), Add("B"));
        a.Network.PairingOpen = b.Network.PairingOpen = true;

        var results = await Task.WhenAll(a.PairWith(b), b.PairWith(a));

        Assert.Contains(PairingResult.Paired, results);
        await Connected(a, b);
    }

    [Fact]
    public async Task Another_identity_than_the_expected_one_is_not_paired()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;

        Assert.Equal(PairingResult.Failed, await a.Network.PairAsync("127.0.0.1", b.Network.Port, new string('0', 64), default));
        Assert.Empty(b.Digits);
    }

    [Fact]
    public async Task A_number_that_differs_from_its_hash_ends_pairing()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        using var channel = await OpenPairingAsync(a, b);
        await channel.SendAsync(PcMessageType.PairHash, new byte[32], default);
        await channel.ExpectAsync(PcMessageType.PairNumber, default);
        await channel.SendAsync(PcMessageType.PairNumber, new byte[32], default);

        await AssertClosed(channel);
        Assert.Empty(b.Digits);
    }

    [Fact]
    public async Task A_second_hash_ends_pairing()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        using var channel = await OpenPairingAsync(a, b);
        await channel.SendAsync(PcMessageType.PairHash, new byte[32], default);
        await channel.SendAsync(PcMessageType.PairHash, new byte[32], default);

        await channel.ExpectAsync(PcMessageType.PairNumber, default);
        await AssertClosed(channel);
        Assert.Empty(b.Digits);
    }

    [Fact]
    public async Task Five_broken_pairings_lock_pairing()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        for (var i = 0; i < 5; i++)
        {
            using var channel = await OpenPairingAsync(a, b);
            await channel.SendAsync(PcMessageType.PairHash, new byte[32], default);
            await channel.ExpectAsync(PcMessageType.PairNumber, default);
            await channel.SendAsync(PcMessageType.PairHash, new byte[32], default);
            await AssertClosed(channel);
        }

        Assert.Equal(PairingResult.Failed, await a.PairWith(b));
        Assert.Empty(b.Digits);
    }

    [Fact]
    public void The_lock_ends_after_ten_minutes_and_success_clears_the_count()
    {
        var now = 0L;
        var gate = new PairingGate(() => now) { IsOpen = true };
        for (var i = 0; i < 4; i++) gate.Count(false);
        gate.Count(true);
        for (var i = 0; i < 4; i++) gate.Count(false);
        Assert.True(gate.TryAccept());
        Assert.False(gate.TryAccept());
        gate.End();

        gate.Count(false);
        now = 599_999;
        Assert.False(gate.TryAccept());
        now = 600_000;
        Assert.True(gate.TryAccept());
    }

    [Theory]
    [InlineData(PcPurpose.Session)]
    [InlineData(PcPurpose.Data)]
    public async Task An_unknown_pc_gets_no_session(PcPurpose purpose)
    {
        var (a, b) = (Add("A"), Add("B"));
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default);
        await channel.SendHelloAsync(new(1, "A", purpose, Token), default);

        await AssertClosed(channel);
        Assert.Empty(b.Network.Devices);
    }

    [Fact]
    public async Task A_message_before_hello_closes_the_connection()
    {
        var (a, b) = (Add("A"), Add("B"));
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default);
        await channel.SendAsync(PcMessageType.Alive, default, default);

        await AssertClosed(channel);
    }

    [Fact]
    public async Task A_client_without_a_certificate_is_refused()
    {
        var b = Add("B");
        using var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", b.Network.Port);
        using var stream = new System.Net.Security.SslStream(client.GetStream(), false, (_, _, _, _) => true);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
        {
            await stream.AuthenticateAsClientAsync("b");
            await stream.WriteAsync(PcMessage.Pack(PcMessageType.Hello, PcJson.Write(new PcHello(1, "A", PcPurpose.Pair, ""))));
            await stream.ReadExactlyAsync(new byte[1]);
        });
    }

    [Fact]
    public async Task Revoking_closes_the_session_and_refuses_the_next()
    {
        var (a, b) = await PairAsync();
        await Connected(a, b);

        b.Profiles.Update(a.Address, saved => saved!.Revoked());

        await Until(() => a.Network.Devices.Count == 0 && b.Network.Devices.Count == 0);
        await Task.Delay(1000);
        Assert.Empty(b.Network.Devices);
        await Assert.ThrowsAsync<IOException>(() => b.Network.SendAsync(a.Address, PcMessageType.Leave));
    }

    [Fact]
    public async Task A_message_on_the_wrong_connection_closes_the_session()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Profiles.Save(new DeviceProfile(a.Address, "A") { Approved = true });
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default);
        await channel.SendHelloAsync(new(1, "A", PcPurpose.Session, Token), default);
        await channel.ReceiveHelloAsync(default);
        await Until(() => b.Network.Devices.Count == 1);

        await channel.SendAsync(PcMessageType.Text, "x"u8.ToArray(), default);

        await Until(() => b.Network.Devices.Count == 0);
        Assert.Empty(b.Received);
    }

    [Theory]
    [InlineData(7, new byte[] { 2 })]
    [InlineData(13, new byte[] { 9 })]
    [InlineData(9, new byte[] { 2, 0, 0 })]
    public async Task A_value_outside_its_range_closes_the_session(byte type, byte[] content)
    {
        var (a, b) = (Add("A"), Add("B"));
        using var channel = await OpenSessionAsync(a, b);

        await channel.SendAsync((PcMessageType)type, content, default);

        await Until(() => b.Network.Devices.Count == 0);
        Assert.Empty(b.Received);
    }

    [Fact]
    public async Task A_data_connection_needs_the_token_and_the_certificate_of_its_session()
    {
        var (a, b, c) = (Add("A"), Add("B"), Add("C"));
        b.Profiles.Save(new DeviceProfile(c.Address, "C") { Approved = true });
        using var channel = await OpenSessionAsync(a, b);

        using var wrongToken = await OpenAsync(a, b, PcPurpose.Data, new string('0', 32));
        await AssertClosed(wrongToken);
        using var wrongPc = await OpenAsync(c, b, PcPurpose.Data, Token);
        await AssertClosed(wrongPc);
        using var data = await OpenAsync(a, b, PcPurpose.Data, Token);
        await data.ReceiveHelloAsync(default);
        using var second = await OpenAsync(a, b, PcPurpose.Data, Token);
        await AssertClosed(second);

        await data.SendAsync(PcMessageType.Text, "x"u8.ToArray(), default);
        await Until(() => b.Received.Any(message => message.Type == PcMessageType.Text));
    }

    [Fact]
    public async Task Another_certificate_at_a_known_address_is_reported_once_and_gets_no_session()
    {
        var (a, b) = (Add("A"), Add("B"));
        var address = DeviceProfile.PcAddress(new string('0', 64));
        b.Profiles.Save(new DeviceProfile(a.Address, "A") { Approved = true });
        a.Profiles.Save(new DeviceProfile(address, "Old") { Approved = true, Host = $"127.0.0.1:{b.Network.Port}" });

        await Until(() => !a.Notices.IsEmpty);
        await Task.Delay(1500);

        Assert.Equal(new StatusMessage(MessageId.PcMismatch, "Old"), Assert.Single(a.Notices));
        Assert.Empty(a.Network.Devices);
        Assert.Empty(b.Network.Devices);
    }

    [Fact]
    public async Task Revoking_during_the_handshake_leaves_no_session()
    {
        var a = Add("A");
        var peer = Add("B");
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        a.Profiles.Save(new DeviceProfile(peer.Address, "B")
        {
            Approved = true, Host = $"127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}"
        });
        using var client = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
        using var channel = await PcChannel.AcceptAsync(client, peer.Identity, default);
        var hello = await channel.ReceiveHelloAsync(default);

        a.Profiles.Update(peer.Address, saved => saved!.Revoked());
        await channel.SendHelloAsync(hello, default);

        await AssertClosed(channel);
        Assert.False(listener.Pending());
        Assert.Empty(a.Network.Devices);
    }

    [Fact]
    public async Task At_most_sixteen_connections_wait_for_hello()
    {
        var (a, b) = (Add("A"), Add("B"));
        var waiting = new List<TcpClient>();
        try
        {
            for (var i = 0; i < 16; i++)
            {
                waiting.Add(new());
                await waiting[^1].ConnectAsync("127.0.0.1", b.Network.Port);
            }
            await Assert.ThrowsAnyAsync<Exception>(() =>
                PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default).WaitAsync(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            foreach (var client in waiting) client.Dispose();
        }
        b.Network.PairingOpen = true;
        await Until(() => a.PairWith(b).GetAwaiter().GetResult() == PairingResult.Paired);
    }

    [Fact]
    public async Task An_error_in_a_receiver_is_reported()
    {
        var (a, b) = await PairAsync();
        await Connected(a, b);
        b.Network.Received += (_, _) => throw new InvalidOperationException();

        await a.Network.SendAsync(b.Address, PcMessageType.Leave);

        await Until(() => b.Notices.Contains(new(MessageId.LinkFailed, "InvalidOperationException")));
        await Connected(a, b);
    }

    [Fact]
    public async Task Pairing_that_cannot_be_saved_is_reported()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Network.PairingOpen = true;
        Directory.CreateDirectory(a.SettingsPath);

        Assert.Equal(PairingResult.Failed, await a.PairWith(b));
        Assert.Contains(a.Notices, notice => notice.Id == MessageId.SettingsFailed);
    }

    [Fact]
    public async Task A_silent_pc_loses_the_session_within_a_second_during_control()
    {
        var (a, b) = (Add("A"), Add("B"));
        b.Profiles.Save(new DeviceProfile(a.Address, "A") { Approved = true });
        using var channel = await PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default);
        await channel.SendHelloAsync(new(1, "A", PcPurpose.Session, Token), default);
        await channel.ReceiveHelloAsync(default);
        await Until(() => b.Network.Devices.Count == 1);
        await Task.Delay(1500);
        Assert.Single(b.Network.Devices);

        var waited = System.Diagnostics.Stopwatch.StartNew();
        b.Network.SetControl(a.Address, true);
        await Until(() => b.Network.Devices.Count == 0);

        Assert.InRange(waited.ElapsedMilliseconds, 900, 1500);
    }

    [Fact]
    public async Task Control_keeps_the_session_while_both_pcs_answer()
    {
        var (a, b) = await PairAsync();
        await Connected(a, b);

        a.Network.SetControl(b.Address, true);
        b.Network.SetControl(a.Address, true);
        await Task.Delay(2500);

        Assert.Single(a.Network.Devices);
        Assert.Single(b.Network.Devices);
    }

    private static bool TrySend(Pc from, Pc to, byte[] picture)
    {
        try
        {
            from.Network.SendAsync(to.Address, PcMessageType.Picture, picture).Wait(5000);
            return true;
        }
        catch (AggregateException)
        {
            return false;
        }
    }

    private static async Task<PcChannel> OpenPairingAsync(Pc a, Pc b)
    {
        for (var attempt = 0; ; attempt++)
        {
            var channel = await PcChannel.ConnectAsync("127.0.0.1", b.Network.Port, a.Identity, default);
            try
            {
                await channel.SendHelloAsync(new(1, "A", PcPurpose.Pair, ""), default);
                await channel.ReceiveHelloAsync(default);
                await channel.ExpectAsync(PcMessageType.PairHash, default);
                return channel;
            }
            catch (IOException) when (attempt < 20)
            {
                channel.Dispose();
                await Task.Delay(50);
            }
        }
    }

    private static async Task<PcChannel> OpenAsync(Pc from, Pc to, PcPurpose purpose, string token)
    {
        var channel = await PcChannel.ConnectAsync("127.0.0.1", to.Network.Port, from.Identity, default);
        await channel.SendHelloAsync(new(1, "A", purpose, token), default);
        return channel;
    }

    private static async Task<PcChannel> OpenSessionAsync(Pc from, Pc to)
    {
        to.Profiles.Save(new DeviceProfile(from.Address, "A") { Approved = true });
        var channel = await OpenAsync(from, to, PcPurpose.Session, Token);
        await channel.ReceiveHelloAsync(default);
        await Until(() => to.Network.Devices.Count == 1);
        return channel;
    }

    private static Task AssertClosed(PcChannel channel) =>
        Assert.ThrowsAnyAsync<IOException>(async () =>
        {
            using var limit = new CancellationTokenSource(5000);
            while (true) await channel.ReceiveAsync(limit.Token);
        });

    private async Task<(Pc A, Pc B)> PairAsync(int secondDialMs = 300)
    {
        var (a, b) = (Add("A", secondDialMs), Add("B", secondDialMs));
        b.Network.PairingOpen = true;
        Assert.Equal(PairingResult.Paired, await a.PairWith(b));
        await Until(() => b.Profiles.For(a.Address) is not null);
        b.Profiles.Update(a.Address, saved => saved! with { Host = $"127.0.0.1:{a.Network.Port}" });
        return (a, b);
    }

    private static Task Connected(Pc a, Pc b) => Until(() => a.Network.Devices.Count == 1 && b.Network.Devices.Count == 1);

    private Pc Add(string name, int secondDialMs = 300)
    {
        var pc = new Pc(Path.Combine(_folder, name), name, secondDialMs);
        _pcs.Add(pc);
        return pc;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 1000; i++)
        {
            if (condition()) return;
            await Task.Delay(10);
        }
        Assert.Fail("The condition was not met within 10 s.");
    }

    private sealed class Pc : IDisposable
    {
        private readonly string _name;
        private readonly int _secondDialMs;
        private int _port;

        public Pc(string folder, string name, int secondDialMs)
        {
            _name = name;
            _secondDialMs = secondDialMs;
            CertificatePath = Path.Combine(folder, "pc.cer");
            Identity = PcIdentity.Open(CertificatePath, KeyName);
            SettingsPath = Path.Combine(folder, "devices.json");
            Profiles = new(SettingsPath);
            Start();
        }

        public string KeyName { get; } = $"LazyControl.Tests.{Guid.NewGuid():N}";
        public string CertificatePath { get; }
        public string SettingsPath { get; }
        public ConcurrentQueue<StatusMessage> Notices { get; } = new();
        public PcIdentity Identity { get; }
        public DeviceProfileStore Profiles { get; }
        public PcNetwork Network { get; private set; } = null!;
        public ConcurrentQueue<PcMessage> Received { get; } = new();
        public string Digits { get; private set; } = "";
        public string Address => DeviceProfile.PcAddress(Identity.Id);

        public void Start()
        {
            Network = new(Identity, _name, Profiles, new()
            {
                Bind = IPAddress.Loopback, Port = _port, Discover = false, SecondDialMs = _secondDialMs, RetryMs = 300
            });
            _port = Network.Port;
            Network.Received += (_, message) => Received.Enqueue(message);
            Network.Notice += Notices.Enqueue;
            Network.Confirm = (_, digits, _) =>
            {
                Digits = digits;
                return Task.FromResult(true);
            };
            Network.Start();
        }

        public void Stop() => Network.Dispose();

        public Task<PairingResult> PairWith(Pc other) =>
            Network.PairAsync("127.0.0.1", other.Network.Port, other.Identity.Id, default).WaitAsync(TimeSpan.FromSeconds(20));

        public void Dispose()
        {
            Network.Dispose();
            Identity.Dispose();
            CngKey.Open(KeyName).Delete();
        }
    }
}
