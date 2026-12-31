using System.Collections.Concurrent;
using System.Net;
using LazyControl.Core;
using LazyControl.Tests.Manage;
using LazyControl.Tests.Phones;

namespace LazyControl.Tests.Files;

public sealed class LostSessionTests : IClassFixture<TestKeys>, IDisposable
{
    private const int Fillers = 64;
    private static readonly byte[] Filler = new byte[1_048_580];
    private readonly TestFolder _folder = new();
    private readonly List<IDisposable> _parts = [];
    private readonly TestKeys _keys;
    private readonly PcPort _port = new();
    private readonly PcNetwork _network;
    private readonly DeviceProfileStore _profiles;
    private readonly FileSharing _here;
    private readonly FileSharing _there;
    private readonly PhonePeer _peer;
    private readonly ConcurrentQueue<RemoteFiles> _copies = [];
    private readonly TaskCompletionSource _stuck = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentQueue<Exception> _failures = [];
    private PcMessageType _held;
    private int _holds;

    public LostSessionTests(TestKeys keys)
    {
        _keys = keys;
        _profiles = _folder.Profiles();
        _here = Keep(new FileSharing(_port, _profiles, () => Folder("here")));
        _here.CopyArrived += _copies.Enqueue;
        _here.SetOn(true);
        _network = Keep(new PcNetwork(Identity("Desk"), "Desk", _profiles, new() { Bind = IPAddress.Loopback, Port = 0, Discover = false }));
        _port.Use(_network);
        var open = _network.OpenFiles!;
        _network.OpenFiles = (address, send) => open(address, message => SendAsync(send, message));
        _network.Start();
        _peer = Keep(new PhonePeer(Identity("Laptop"), _network.Port, "pc"));
        _profiles.Save(Profile(_peer.Address));
        var profiles = _folder.Profiles("there.json");
        profiles.Save(Profile(DeviceProfile.PcAddress(_network.Id)));
        _there = Keep(new FileSharing(_peer, profiles, () => Folder("there")));
        _there.SetOn(true);
    }

    public void Dispose()
    {
        for (var part = _parts.Count - 1; part >= 0; part--) _parts[part].Dispose();
        _keys.DeleteAll();
        _folder.Dispose();
    }

    [Theory]
    [InlineData(PcMessageType.List)]
    [InlineData(PcMessageType.Read)]
    public async Task ATransferGoesOnAfterTheSessionWasLostWhileItAsked(PcMessageType held)
    {
        await ConnectAsync();
        Hold(held);
        Assert.True(_there.Send(_peer.PcAddress, [Source()]));
        await LoseAsync();
        Assert.True(_here.Exchanges.Single().State is FileExchangeState.Waiting or FileExchangeState.Running);
        await ConnectAsync();
        await Limits.Until(() => _here.Exchanges.Single().State == FileExchangeState.Done, 15);
        Assert.Equal(3_000_000, Directory.EnumerateFiles(Folder("here"), "source.bin", SearchOption.AllDirectories).Sum(path => new FileInfo(path).Length));
    }

    [Theory]
    [InlineData(PcMessageType.List)]
    [InlineData(PcMessageType.Read)]
    public async Task APasteGoesOnAfterTheSessionWasLostWhileItAsked(PcMessageType held)
    {
        await ConnectAsync();
        _there.Copied([Source()]);
        await Limits.Until(() => _copies.Count == 1);
        var copy = _copies.Single();
        if (held == PcMessageType.Read) Assert.Single(copy.List());
        Hold(held);
        var pasting = Task.Run(() =>
        {
            copy.List();
            using var stream = copy.Open(0);
            var content = new MemoryStream();
            stream.CopyTo(content);
            return content.Length;
        });
        await LoseAsync();
        Assert.False(pasting.IsCompleted);
        await ConnectAsync();
        Assert.Equal(3_000_000, await pasting.WaitAsync(TimeSpan.FromSeconds(15)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACancelByTheUserEndsTheTransferAlsoWhenTheSessionIsLost(bool isCancelledFirst)
    {
        await ConnectAsync();
        Hold(PcMessageType.Read);
        Assert.True(_there.Send(_peer.PcAddress, [Source()]));
        await _stuck.Task.WaitAsync(Limits.Wait);
        var number = _here.Exchanges.Single().Number;
        if (isCancelledFirst) _here.Cancel(number);
        _peer.LoseSession();
        if (!isCancelledFirst) _here.Cancel(number);
        await Limits.Until(() => _port.Devices.Count == 0 && _here.Exchanges.Single().State == FileExchangeState.Cancelled);
        await ConnectAsync();
        await Limits.Until(() => _there.Exchanges.Single().State == FileExchangeState.Cancelled);
        Assert.Equal(FileExchangeState.Cancelled, _here.Exchanges.Single().State);
        Assert.Empty(Directory.EnumerateFiles(Folder("here"), "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACancelThatMeetsALostLinkIsACancel(bool isAskedAgain)
    {
        FileTransfer transfer = null!;
        var link = new FileLink(_ =>
        {
            transfer.Cancel();
            throw isAskedAgain ? new IOException("lost") : new ObjectDisposedException("lost");
        }, _ => throw new InvalidOperationException());
        transfer = new("11111111111111111111111111111111", Folder("here"), _ => Task.FromResult(link));
        Assert.Equal(FileTransferState.Cancelled, await transfer.RunAsync().WaitAsync(Limits.Wait));
    }

    [Fact]
    public async Task ALostSessionFailsItsMessagesAndDoesNotCancelThem()
    {
        using var release = new ManualResetEventSlim();
        _peer.Received += (_, message) =>
        {
            if (message.Type == PcMessageType.Text) release.Wait();
        };
        await ConnectAsync();
        var content = new byte[1_048_576];
        Array.Fill(content, (byte)'a');
        var sent = Enumerable.Range(0, Fillers).Select(_ => _port.SendAsync(_peer.Address, PcMessageType.Text, content)).ToList();
        _peer.LoseSession();
        try
        {
            await Limits.Until(() => sent.All(task => task.IsCompleted));
        }
        finally
        {
            release.Set();
        }
        Assert.Contains(sent, task => task.IsFaulted);
        Assert.DoesNotContain(sent, task => task.IsCanceled);
        Assert.All(sent.Where(task => task.IsFaulted), task => Assert.True(task.Exception!.InnerException is IOException or ObjectDisposedException));
    }

    private void Hold(PcMessageType type)
    {
        _held = type;
        _holds = 1;
    }

    private async Task SendAsync(Func<PcMessage, Task> send, PcMessage message)
    {
        if (message.Type != _held || Interlocked.Exchange(ref _holds, 0) == 0)
        {
            await send(message);
            return;
        }
        foreach (var filling in Enumerable.Range(0, Fillers).Select(_ => send(new(PcMessageType.Bytes, Filler))).ToList())
            _ = filling.ContinueWith(sent => sent.Exception, TaskScheduler.Default);
        var sending = send(message);
        _stuck.SetResult();
        try
        {
            await sending;
        }
        catch (Exception error)
        {
            _failures.Enqueue(error);
            throw;
        }
    }

    private async Task LoseAsync()
    {
        await _stuck.Task.WaitAsync(Limits.Wait);
        _peer.LoseSession();
        await Limits.Until(() => _failures.Count == 1 && _port.Devices.Count == 0 && !_peer.IsConnected);
    }

    private async Task ConnectAsync()
    {
        await _peer.ConnectAsync();
        await Limits.Until(() => _here.Receivers.Count == 1 && _there.Receivers.Count == 1);
    }

    private static DeviceProfile Profile(string address) => new(address, "Other")
    {
        Approved = true, SendsFiles = true, ReceivesFiles = true, SendsClipboard = true, ReceivesClipboard = true
    };

    private string Source()
    {
        var path = Path.Combine(Folder("source"), "source.bin");
        File.WriteAllBytes(path, new byte[3_000_000]);
        return path;
    }

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_folder.Path, name)).FullName;

    private PcIdentity Identity(string name) => Keep(_keys.Open(Path.Combine(_folder.Path, $"{name}.cer")));

    private T Keep<T>(T part) where T : IDisposable
    {
        _parts.Add(part);
        return part;
    }
}
