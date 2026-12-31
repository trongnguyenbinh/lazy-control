using System.Text.Json;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Files;

public sealed class OfferAgainTests : IDisposable
{
    private const string Laptop = "pc:laptop";
    private const string Desk = "pc:desk";
    private readonly TestFolder _folder = new();
    private readonly FakePort _port = new();
    private readonly FileSharing _files;
    private readonly List<FileSharing> _receivers = [];

    public OfferAgainTests() => _files = Sharing(_port, "desk", Laptop);

    public void Dispose()
    {
        _files.Dispose();
        foreach (var receiver in _receivers) receiver.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public async Task ASendOfferThatWasLostOnItsWayGoesOutAsNew()
    {
        Join(_port, Laptop);
        _port.BeforeSend = type => type == PcMessageType.Offer ? throw new IOException("lost") : Task.CompletedTask;
        Send();
        await Limits.Until(() => _files.Exchanges[0].State == FileExchangeState.Offered);
        await Task.Delay(50);
        _port.Disconnect(Laptop);
        _port.BeforeSend = _ => Task.CompletedTask;
        Join(_port, Laptop);
        var offer = await OfferAsync(_port);
        Assert.False(Again(offer));

        var there = Receiver();
        there.Port.Receive(Desk, PcMessageType.Offer, offer);
        Assert.Equal("accepted", await StateAsync(there.Port));
        Assert.Single(there.Files.Exchanges);
    }

    [Fact]
    public async Task AfterALostAnswerTheReceiverGoesOnWithTheSameTransfer()
    {
        Join(_port, Laptop);
        Send();
        var there = Receiver();
        var first = await OfferAsync(_port);
        Assert.False(Again(first));
        there.Port.Receive(Desk, PcMessageType.Offer, first);
        Assert.Equal("accepted", await StateAsync(there.Port));

        Reconnect(_port, Laptop);
        Reconnect(there.Port, Desk);
        var second = await OfferAsync(_port);
        Assert.False(Again(second));
        Assert.Equal(Id(first), Id(second));
        there.Port.Receive(Desk, PcMessageType.Offer, second);
        Assert.Equal("accepted", await StateAsync(there.Port));
        Assert.False(Assert.Single(there.Files.Exchanges).IsEnded);
    }

    [Fact]
    public async Task AReceiverThatWasRestartedCancelsTheOfferItAnswered()
    {
        Join(_port, Laptop);
        Send();
        var id = Id(await OfferAsync(_port));
        Answer(id, "accepted");
        Reconnect(_port, Laptop);
        var offer = await OfferAsync(_port);
        Assert.True(Again(offer));

        var restarted = Receiver();
        restarted.Port.Receive(Desk, PcMessageType.Offer, offer);
        Assert.Equal("cancelled", await StateAsync(restarted.Port));
        Assert.Empty(restarted.Files.Exchanges);
        Answer(id, "cancelled");
        Assert.Equal(FileExchangeState.Cancelled, _files.Exchanges[0].State);
    }

    [Theory]
    [InlineData("accepted")]
    [InlineData("paused")]
    [InlineData("running")]
    public async Task AnyStateMakesTheNextSendOffersARepeat(string state)
    {
        Join(_port, Laptop);
        Send();
        var id = Id(await OfferAsync(_port));
        Answer(id, state);
        for (var repeat = 1; repeat <= 2; repeat++)
        {
            Reconnect(_port, Laptop);
            var offer = await OfferAsync(_port);
            Assert.True(Again(offer));
            Assert.Equal(id, Id(offer));
        }
    }

    [Fact]
    public async Task TheStateOfOneOfferDoesNotCountForAnother()
    {
        Join(_port, Laptop);
        Send("one.txt");
        var one = Id(await OfferAsync(_port));
        Send("two.txt");
        await OfferAsync(_port);
        Answer(one, "accepted");
        Reconnect(_port, Laptop);
        var offers = new[] { await OfferAsync(_port), await OfferAsync(_port) };
        Assert.Equal([true, false], offers.OrderByDescending(offer => Id(offer) == one).Select(Again));
    }

    [Theory]
    [InlineData("copy")]
    [InlineData("shelf")]
    public async Task CopyAndShelfAreARepeatWithoutAnAnswer(string kind)
    {
        Join(_port, Laptop);
        if (kind == "copy") _files.Copied([Write("one.txt")]);
        else _files.Shelve([Write("one.txt")]);
        var first = await OfferAsync(_port);
        Assert.Equal(kind, JsonDocument.Parse(first).RootElement.GetProperty("kind").GetString());
        Assert.False(Again(first));
        Reconnect(_port, Laptop);
        Assert.True(Again(await OfferAsync(_port)));
    }

    private static void Join(FakePort port, string address)
    {
        port.Connect(address, 4);
        port.Receive(address, PcMessageType.FilesOn, "\u0001");
    }

    private static void Reconnect(FakePort port, string address)
    {
        port.Disconnect(address);
        Join(port, address);
    }

    private static async Task<string> OfferAsync(FakePort port) => await NextAsync(port, PcMessageType.Offer);

    private static async Task<string?> StateAsync(FakePort port) =>
        JsonDocument.Parse(await NextAsync(port, PcMessageType.OfferState)).RootElement.GetProperty("state").GetString();

    private static async Task<string> NextAsync(FakePort port, PcMessageType type)
    {
        var next = await port.NextAsync();
        while (next.Type != type) next = await port.NextAsync();
        return next.Json;
    }

    private static bool Again(string offer) => JsonDocument.Parse(offer).RootElement.GetProperty("again").GetBoolean();

    private static string Id(string offer) => JsonDocument.Parse(offer).RootElement.GetProperty("id").GetString()!;

    private void Answer(string id, string state) =>
        _port.Receive(Laptop, PcMessageType.OfferState, "{\"id\":\"" + id + "\",\"state\":\"" + state + "\"}");

    private void Send(string name = "one.txt") => Assert.True(_files.Send(Laptop, [Write(name)]));

    private (FakePort Port, FileSharing Files) Receiver()
    {
        var port = new FakePort();
        var files = Sharing(port, "laptop", Desk);
        _receivers.Add(files);
        Join(port, Desk);
        return (port, files);
    }

    private FileSharing Sharing(FakePort port, string name, string other)
    {
        var profiles = _folder.Profiles($"{name}.json");
        profiles.Save(new DeviceProfile(other, "Other") { Approved = true, SendsFiles = true, ReceivesFiles = true, ReceivesClipboard = true });
        var files = new FileSharing(port, profiles, () => Path.Combine(_folder.Path, name));
        files.SetOn(true);
        return files;
    }

    private string Write(string name)
    {
        var path = Path.Combine(_folder.Path, name);
        File.WriteAllText(path, "content");
        return path;
    }
}
