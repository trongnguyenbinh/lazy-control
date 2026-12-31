using System.Buffers.Binary;
using System.Text.Json;
using System.Threading.Channels;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Files;

public sealed class CancelResultTests : IDisposable
{
    private const string Laptop = "pc:laptop";
    private const string Desk = "pc:desk";
    private const string Incoming = "11111111111111111111111111111111";
    private readonly TestFolder _folder = new();
    private readonly FakePort _port = new();
    private readonly DeviceProfileStore _profiles;
    private readonly FileSharing _files;

    public CancelResultTests()
    {
        _profiles = _folder.Profiles();
        foreach (var address in new[] { Laptop, Desk }) _profiles.Save(Profile(address));
        _files = new(_port, _profiles, () => Path.Combine(_folder.Path, "received"));
        _files.SetOn(true);
    }

    public void Dispose()
    {
        _files.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("done", "failed", FileExchangeState.Done)]
    [InlineData("failed", "done", FileExchangeState.Failed)]
    public async Task OneResultReplacesTheOwnCancel(string result, string later, FileExchangeState shown)
    {
        var id = await SendAsync();
        CancelNewest();
        Assert.Equal(FileExchangeState.Cancelled, Newest.State);
        Answer(id, result);
        Assert.Equal(shown, Newest.State);
        Answer(id, later);
        Assert.Equal(shown, Newest.State);
        await AssertNotSentAgainAsync(id);
    }

    [Fact]
    public async Task OtherStatesDoNotReplaceTheCancelAndDoNotUseItUp()
    {
        var id = await SendAsync();
        CancelNewest();
        foreach (var state in new[] { "accepted", "paused", "running", "refused", "cancelled", "gone" })
        {
            Answer(id, state);
            Assert.Equal(FileExchangeState.Cancelled, Newest.State);
        }
        Answer(id, "done");
        Assert.Equal(FileExchangeState.Done, Newest.State);
    }

    [Theory]
    [InlineData(true, "failed", FileExchangeState.Cancelled)]
    [InlineData(false, "failed", FileExchangeState.Cancelled)]
    [InlineData(false, "done", FileExchangeState.Done)]
    public async Task AFailureThatTheCancelCausedStaysACancel(bool isList, string result, FileExchangeState shown)
    {
        var id = await SendAsync();
        var link = Link(Laptop, out var answers);
        CancelNewest();
        await AskAfterTheEndAsync(link, answers, id, isList);
        Answer(id, result);
        Assert.Equal(shown, Newest.State);
    }

    [Fact]
    public async Task ARequestForAnotherOfferDoesNotCount()
    {
        var one = await SendAsync();
        CancelNewest();
        var two = await SendAsync();
        CancelNewest();
        var link = Link(Laptop, out var answers);
        await AskAfterTheEndAsync(link, answers, one, isList: false);
        Answer(two, "failed");
        Answer(one, "failed");
        Assert.Equal([FileExchangeState.Failed, FileExchangeState.Cancelled], _files.Exchanges.Select(exchange => exchange.State));
    }

    [Theory]
    [InlineData("done")]
    [InlineData("failed")]
    public async Task AResultInALaterSessionIsIgnored(string result)
    {
        var id = await SendAsync();
        CancelNewest();
        _port.Disconnect(Laptop);
        Join(Laptop);
        Answer(id, result);
        Assert.Equal(FileExchangeState.Cancelled, Newest.State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancelThatWasNeverSentWaitsForNoResult(bool isConnectedAgain)
    {
        var id = await SendAsync();
        _port.Disconnect(Laptop);
        if (isConnectedAgain) _port.Connect(Laptop, 4);
        CancelNewest();
        if (!isConnectedAgain) _port.Connect(Laptop, 4);
        _port.Receive(Laptop, PcMessageType.FilesOn, "\u0001");
        Answer(id, "failed");
        Assert.Equal(FileExchangeState.Cancelled, Newest.State);
    }

    [Theory]
    [InlineData("cancelled", FileExchangeState.Cancelled)]
    [InlineData("refused", FileExchangeState.Refused)]
    [InlineData("failed", FileExchangeState.Failed)]
    public async Task AnEndByTheReceiverIsNotReplaced(string end, FileExchangeState shown)
    {
        var id = await SendAsync();
        Answer(id, end);
        Answer(id, "done");
        Assert.Equal(shown, Newest.State);
    }

    [Fact]
    public async Task AnOfferThatEndedAsGoneIsNotReplaced()
    {
        var id = await SendAsync();
        _profiles.Save(Profile(Laptop) with { ReceivesFiles = false });
        Assert.Equal(FileExchangeState.Cancelled, Newest.State);
        Answer(id, "done");
        Assert.Equal(FileExchangeState.Cancelled, Newest.State);
    }

    [Theory]
    [InlineData(false, "done", FileExchangeState.Done)]
    [InlineData(true, "failed", FileExchangeState.Failed)]
    public async Task AReceiverThatIsMovingTheFilesGoesOnAndTellsTheResult(bool isUnreadable, string result, FileExchangeState shown)
    {
        Join(Desk);
        var link = Link(Desk, out var requests);
        _port.Receive(Desk, PcMessageType.Offer, Offer());
        await ListAsync(link, requests, "a.txt", "b.txt", "c.txt");
        var reads = new[] { await ReadAsync(requests), await ReadAsync(requests), await ReadAsync(requests) }.OrderBy(read => read.Item).ToList();
        Content(link, reads[0]);
        Content(link, reads[1]);
        var received = Path.Combine(_folder.Path, "received");
        var held = await HoldAsync(Path.Combine(received, ".lazy-control-partial", Incoming, "b.txt"));
        using (held)
        {
            if (isUnreadable) Refuse(link, reads[2].Request, 3);
            else Content(link, reads[2]);
            await Limits.Until(() => File.Exists(Path.Combine(received, "a.txt")));
            _port.Receive(Desk, PcMessageType.OfferState, State(Incoming, "cancelled"));
        }
        Assert.Equal("accepted", await StateAsync());
        Assert.Equal(result, await StateAsync());
        Assert.Equal(shown, Newest.State);
        Assert.True(File.Exists(Path.Combine(received, "b.txt")));
        Assert.Equal(!isUnreadable, File.Exists(Path.Combine(received, "c.txt")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AReceiverThatStoppedForTheCancelTellsNoResult(bool isListOpen)
    {
        Join(Desk);
        var link = Link(Desk, out var requests);
        for (var round = 0; round < 300; round++)
        {
            var id = round.ToString("x32");
            _port.Receive(Desk, PcMessageType.Offer, Offer(id));
            if (!isListOpen) await ListAsync(link, requests, "a.txt");
            var open = await requests.ReadAsync().AsTask().WaitAsync(Limits.Wait);
            _port.Receive(Desk, PcMessageType.OfferState, State(id, "cancelled"));
            Refuse(link, isListOpen ? open.AsList.Request : open.AsRead.Request, 1);
            Assert.Equal("accepted", await StateAsync());
            Assert.Equal("cancelled", await StateAsync());
        }
    }

    private FileExchangeInfo Newest => _files.Exchanges[0];

    private void CancelNewest() => _files.Cancel(Newest.Number);

    private async Task<string> SendAsync()
    {
        if (_port.Devices.Count == 0) Join(Laptop);
        var path = Path.Combine(_folder.Path, "one.txt");
        await File.WriteAllTextAsync(path, "content");
        Assert.True(_files.Send(Laptop, [path]));
        var id = Text(await NextAsync(PcMessageType.Offer), "id");
        Answer(id, "accepted");
        return id;
    }

    private async Task AssertNotSentAgainAsync(string id)
    {
        _port.Disconnect(Laptop);
        Join(Laptop);
        Assert.NotEqual(id, await SendAsync());
    }

    private static async Task AskAfterTheEndAsync(FileLink link, ChannelReader<PcMessage> answers, string id, bool isList)
    {
        link.Handle(isList
            ? new(PcMessageType.List, PcJson.Write(new FileListRequest(7, id, 0)))
            : new(PcMessageType.Read, new FileReadRequest(7, id, 0, 0, 7).Write()));
        var answer = await answers.ReadAsync().AsTask().WaitAsync(Limits.Wait);
        Assert.Equal(PcMessageType.ReadFailed, answer.Type);
        Assert.Equal([7, 0, 0, 0, 1], answer.Content);
    }

    private static async Task ListAsync(FileLink link, ChannelReader<PcMessage> requests, params string[] names)
    {
        var request = await requests.ReadAsync().AsTask().WaitAsync(Limits.Wait);
        var items = names.Select(name => new FileItem(name, 1, 1_700_000_000_000, null)).ToList();
        link.Handle(new(PcMessageType.Items, PcJson.Write(new FileItems(request.AsList.Request, items, false))));
    }

    private static async Task<FileReadRequest> ReadAsync(ChannelReader<PcMessage> requests) =>
        (await requests.ReadAsync().AsTask().WaitAsync(Limits.Wait)).AsRead;

    private static void Content(FileLink link, FileReadRequest request)
    {
        var content = new byte[4 + request.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(content, request.Request);
        link.Handle(new(PcMessageType.Bytes, content));
    }

    private static void Refuse(FileLink link, uint request, byte reason)
    {
        var content = new byte[5];
        BinaryPrimitives.WriteUInt32LittleEndian(content, request);
        content[4] = reason;
        link.Handle(new(PcMessageType.ReadFailed, content));
    }

    private static async Task<FileStream> HoldAsync(string path)
    {
        FileStream? held = null;
        await Limits.Until(() =>
        {
            try
            {
                var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                if (file.Length == 1) held = file;
                else file.Dispose();
            }
            catch (IOException)
            {
                return false;
            }
            return held is not null;
        });
        return held!;
    }

    private FileLink Link(string address, out ChannelReader<PcMessage> sent)
    {
        var channel = Channel.CreateUnbounded<PcMessage>();
        sent = channel.Reader;
        return _port.OpenFiles!(address, message => channel.Writer.WriteAsync(message).AsTask());
    }

    private void Join(string address)
    {
        _port.Connect(address, 4);
        _port.Receive(address, PcMessageType.FilesOn, "\u0001");
    }

    private void Answer(string id, string state) => _port.Receive(Laptop, PcMessageType.OfferState, State(id, state));

    private async Task<string> StateAsync() => Text(await NextAsync(PcMessageType.OfferState), "state");

    private async Task<string> NextAsync(PcMessageType type)
    {
        var next = await _port.NextAsync();
        while (next.Type != type) next = await _port.NextAsync();
        return next.Json;
    }

    private static string Text(string json, string name) => JsonDocument.Parse(json).RootElement.GetProperty(name).GetString()!;

    private static string State(string id, string state) => "{\"id\":\"" + id + "\",\"state\":\"" + state + "\"}";

    private static string Offer(string id = Incoming) =>
        "{\"id\":\"" + id + "\",\"kind\":\"send\",\"count\":3,\"name\":\"a.txt\",\"again\":false}";

    private static DeviceProfile Profile(string address) =>
        new(address, "Other") { Approved = true, SendsFiles = true, ReceivesFiles = true };
}
