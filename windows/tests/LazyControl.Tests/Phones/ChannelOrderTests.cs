using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Phones;

public sealed class ChannelOrderTests : IDisposable
{
    private readonly TestFolder _folder = new();
    private readonly string[] _keys = [$"LazyControl.Tests.{Guid.NewGuid():N}", $"LazyControl.Tests.{Guid.NewGuid():N}"];

    public void Dispose()
    {
        foreach (var key in _keys)
            if (CngKey.Exists(key)) CngKey.Open(key).Delete();
        _folder.Dispose();
    }

    [Fact]
    public async Task MessagesArriveInTheOrderOfTheCallsAlsoWhenTheyWait()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var ownIdentity = PcIdentity.Open(Path.Combine(_folder.Path, "own.cer"), _keys[0]);
        using var otherIdentity = PcIdentity.Open(Path.Combine(_folder.Path, "other.cer"), _keys[1]);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var accepting = AcceptAsync();
        using var own = await PcChannel.ConnectAsync("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, ownIdentity, limit.Token);
        using var other = await accepting;
        var sending = new List<Task> { own.SendAsync(PcMessageType.Picture, new byte[8_000_000], limit.Token) };
        Assert.False(sending[0].IsCompleted);
        for (var number = 0; number < 1000; number++) sending.Add(own.SendAsync(PcMessageType.Write, Encoding.UTF8.GetBytes($"{number}"), limit.Token));
        sending.Add(own.SendAsync(PcMessageType.TakeBack, default, limit.Token));
        Assert.Equal(PcMessageType.Picture, (await other.ReceiveAsync(limit.Token)).Type);
        for (var number = 0; number < 1000; number++) Assert.Equal($"{number}", Encoding.UTF8.GetString((await other.ReceiveAsync(limit.Token)).Content));
        Assert.Equal(PcMessageType.TakeBack, (await other.ReceiveAsync(limit.Token)).Type);
        await Task.WhenAll(sending);

        async Task<PcChannel> AcceptAsync() => await PcChannel.AcceptAsync(await listener.AcceptTcpClientAsync(limit.Token), otherIdentity, limit.Token);
    }
}
