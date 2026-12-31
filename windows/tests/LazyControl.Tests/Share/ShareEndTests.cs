using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Share;

[Collection("Share over the network")]
public sealed class ShareEndTests : IDisposable
{
    private const int Large = 40_000_000;
    private static readonly ShareNetwork Home = new("127.0.0.1", "Home", true);
    private static readonly ShareNetwork Other = new("127.0.0.2", "Other", false);
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"share-{Guid.NewGuid():N}")).FullName;
    private readonly HttpClient _client = new(new SocketsHttpHandler { UseProxy = false });
    private readonly SleepingClock _clock = new();
    private IReadOnlyList<ShareNetwork> _networks = [Home];
    private QuickShare? _share;

    public void Dispose()
    {
        _share?.Dispose();
        _client.Dispose();
        SpinWait.SpinUntil(() =>
        {
            try
            {
                Directory.Delete(_folder, recursive: true);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
        }, 2000);
    }

    [Fact]
    public async Task ALinkThatEndedDuringSleepClosesSoonAfterwards()
    {
        var link = Open(new(), 10);
        var changes = 0;
        _share!.Changed += () => Interlocked.Increment(ref changes);
        _clock.Sleep(700);
        _clock.Awake.Advance(1);
        Assert.True(changes > 0);
        Assert.True(_share.View is { HasExpired: true, Content: null, Link: null });
        await Assert.ThrowsAsync<SocketException>(() => Connect(link));
    }

    [Fact]
    public async Task ASlowButSteadyReaderGetsTheWholeFile()
    {
        const int size = 700_000;
        var link = Open(new() { SendTime = TimeSpan.FromMilliseconds(500) }, size);
        using var socket = await Connect(link, receiveBuffer: 4096);
        await Ask(socket, link);
        var buffer = new byte[4096];
        var received = 0;
        while (await socket.ReceiveAsync(buffer) is > 0 and var count)
        {
            received += count;
            await Task.Delay(TimeSpan.FromMilliseconds(count / 4096.0 * 20));
        }
        Assert.InRange(received, size, size + 2000);
        await Until(() => _share!.View is { Running: 0, Finished: 1 });
    }

    [Fact]
    public async Task AReaderThatStopsReadingIsCutOff()
    {
        var link = Open(new() { SendTime = TimeSpan.FromMilliseconds(400) }, Large);
        using var socket = await Connect(link);
        await Ask(socket, link);
        await Until(() => _share!.View.Running == 1);
        await Until(() => _share!.View is { Running: 0, Finished: 0 });
        var received = 0L;
        try
        {
            var buffer = new byte[100_000];
            while (await socket.ReceiveAsync(buffer) is > 0 and var count) received += count;
        }
        catch (SocketException)
        {
        }
        Assert.True(received < Large);
    }

    [Fact]
    public async Task AllDevicesTogetherHaveAtMost32Connections()
    {
        var link = Open(new(), 10);
        var idle = new List<Socket>();
        try
        {
            foreach (var (device, count) in new[] { (11, 10), (12, 10), (13, 10), (14, 2) })
                for (var number = 0; number < count; number++) idle.Add(await Connect(link, from: device));
            Assert.Equal("", await Answer(link, from: 15));
            idle[^1].Dispose();
            var answer = "";
            for (var attempt = 0; attempt < 50 && answer.Length == 0; attempt++)
            {
                await Task.Delay(50);
                answer = await Answer(link, from: 15);
            }
            Assert.StartsWith("HTTP/1.1 200 ", answer);
        }
        finally
        {
            idle.ForEach(socket => socket.Dispose());
        }
    }

    [Fact]
    public async Task AFileDeletedDuringTheDownloadIsSentToTheEnd()
    {
        var link = Open(new(), Large);
        using var answer = await _client.GetAsync($"{link}/0", HttpCompletionOption.ResponseHeadersRead);
        File.Delete(Path.Combine(_folder, "a.bin"));
        Assert.Equal(Large, (await answer.Content.ReadAsByteArrayAsync()).Length);
        Assert.Equal(HttpStatusCode.Gone, (await _client.GetAsync($"{link}/0")).StatusCode);
    }

    [Fact]
    public async Task TheLinkStopsWhenItsAddressIsGone()
    {
        _networks = [Home, Other];
        var link = Open(new(), 10);
        _networks = [Other];
        _share!.RefreshNetworks();
        Assert.True(_share.View is { Content: null, Link: null, HasExpired: false, Problem: ShareProblem.NetworkGone });
        await Assert.ThrowsAsync<SocketException>(() => Connect(link));
        _share.ShareText("again");
        Assert.True(_share.View is { Problem: null, Address: "127.0.0.2" });
    }

    [Fact]
    public async Task AnotherNetworkOnlyRefreshesTheList()
    {
        var link = Open(new(), 10);
        _networks = [Other, Home];
        _share!.RefreshNetworks();
        Assert.Equal(link, _share.View.Link);
        Assert.Equal([Other, Home], _share.View.Networks);
        Assert.StartsWith("HTTP/1.1 200 ", await Answer(link, from: 1));
        _networks = [Home];
        _share.RefreshNetworks();
        Assert.Equal(link, _share.View.Link);
        Assert.Equal([Home], _share.View.Networks);
    }

    [Fact]
    public async Task RunningDownloadsAfterTheEndDoNotDependOnTheList()
    {
        var link = Open(new(), Large);
        using var answer = await _client.GetAsync($"{link}/0", HttpCompletionOption.ResponseHeadersRead);
        _clock.Awake.Advance(600);
        _networks = [];
        _share!.RefreshNetworks();
        Assert.True(_share.View is { HasExpired: true, Running: 1, Problem: null });
        Assert.Equal(Large, (await answer.Content.ReadAsByteArrayAsync()).Length);
    }

    [Fact]
    public void WithoutALinkANetworkChangeSaysNothing()
    {
        _share = new(() => Core.Texts.For("en"), () => _networks, _clock);
        var changes = 0;
        _share.Changed += () => changes++;
        _networks = [];
        _share.RefreshNetworks();
        Assert.Equal(0, changes);
        Assert.Null(_share.View.Problem);
    }

    private string Open(ShareLimits limits, int size)
    {
        var path = Path.Combine(_folder, "a.bin");
        File.WriteAllBytes(path, new byte[size]);
        _share = new(() => Core.Texts.For("en"), () => _networks, _clock, limits);
        _share.ShareFiles([path]);
        return _share.View.Link!;
    }

    private static async Task<Socket> Connect(string link, int from = 1, int? receiveBuffer = null)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        if (receiveBuffer is { } size) socket.ReceiveBufferSize = size;
        socket.Bind(new IPEndPoint(IPAddress.Parse($"127.0.0.{from}"), 0));
        await socket.ConnectAsync(IPAddress.Loopback, new Uri(link).Port);
        return socket;
    }

    private static async Task Ask(Socket socket, string link) =>
        await socket.SendAsync(Encoding.ASCII.GetBytes($"GET {new Uri(link).AbsolutePath}/0 HTTP/1.1\r\nHost: {new Uri(link).Authority}\r\n\r\n"));

    private static async Task<string> Answer(string link, int from)
    {
        using var socket = await Connect(link, from);
        try
        {
            await Ask(socket, link);
            var buffer = new byte[4096];
            return Encoding.ASCII.GetString(buffer, 0, await socket.ReceiveAsync(buffer));
        }
        catch (SocketException)
        {
            return "";
        }
    }

    private static async Task Until(Func<bool> isTrue)
    {
        var watch = Stopwatch.StartNew();
        while (!isTrue())
        {
            Assert.True(watch.ElapsedMilliseconds < 10_000, "It did not happen in time.");
            await Task.Delay(5);
        }
    }

    private sealed class SleepingClock : TimeProvider
    {
        private long _slept;

        public ManualClock Awake { get; } = new();
        public override long TimestampFrequency => Awake.TimestampFrequency;

        public void Sleep(double seconds) => Interlocked.Add(ref _slept, TimeSpan.FromSeconds(seconds).Ticks);

        public override long GetTimestamp() => Awake.GetTimestamp() + Interlocked.Read(ref _slept);

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            Awake.CreateTimer(callback, state, dueTime, period);
    }
}
