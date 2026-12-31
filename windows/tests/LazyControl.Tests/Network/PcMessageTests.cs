using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class PcMessageTests
{
    private static readonly JsonElement Samples = JsonDocument.Parse(File.ReadAllText(FindSamples())).RootElement;

    public static TheoryData<string> Valid => Names("messages");
    public static TheoryData<string> Invalid => Names("invalid");
    public static TheoryData<string> AllowedPaths => Paths("allowed");
    public static TheoryData<string> RefusedPaths => Paths("refused");

    private static TheoryData<string> Paths(string kind) =>
        new(Samples.GetProperty("paths").GetProperty(kind).EnumerateArray().Select(path => path.GetString()!));

    [Theory]
    [MemberData(nameof(AllowedPaths))]
    public void An_allowed_path_is_allowed(string path) => Assert.True(FileNames.IsAllowed(path));

    [Theory]
    [MemberData(nameof(RefusedPaths))]
    public void A_refused_path_is_refused(string path)
    {
        Assert.False(FileNames.IsAllowed(path));
        Assert.Throws<InvalidDataException>(() => FileNames.Under(Path.GetTempPath(), path));
    }

    [Fact]
    public void File_messages_are_read_and_written_like_the_samples()
    {
        const string id = "00112233445566778899aabbccddeeff";
        Assert.Equal(new FileOfferMessage(id, FileOfferKind.Send, 2, "report.docx", false), Read("offer").AsOffer);
        Assert.Equal(Read("offer").Content, PcJson.Write(new FileOfferMessage(id, FileOfferKind.Send, 2, "report.docx", false)));
        Assert.Equal(new FileStateMessage(id, FileOfferState.Paused), Read("offerState paused").AsOfferState);
        Assert.Equal(new FileListRequest(7, id, 0), Read("list").AsList);
        var items = Read("items").AsItems;
        Assert.Equal(new FileItem("photos/a.jpg", 5_000_000_000, 1_767_225_600_000, 3), items.Items[1]);
        Assert.True(items.Items[0].IsFolder);
        Assert.Equal(Read("items").Content, PcJson.Write(items));
        var read = new FileReadRequest(8, id, 1, 4_294_967_296, 1_048_576);
        Assert.Equal(read, Read("read").AsRead);
        Assert.Equal(Read("read").Content, read.Write());
        Assert.Equal(8u, Read("bytes").AsBytes.Request);
        Assert.Equal("abc"u8.ToArray(), Read("bytes").AsBytes.Content.ToArray());
        Assert.Equal(new FileReadFailure(8, FileReadReason.Changed), Read("readFailed changed").AsReadFailed);
        Assert.Equal(PcPurpose.Files, PcHello.Read(Read("hello for files")).Purpose);
    }

    [Theory]
    [MemberData(nameof(Valid))]
    public async Task A_sample_is_written_and_read(string name)
    {
        var sample = Find("messages", name);
        var type = (PcMessageType)sample.GetProperty("type").GetByte();
        var content = Bytes(sample, "content");
        var message = Bytes(sample, "message");

        Assert.Equal(message, PcMessage.Pack(type, content));
        var read = await PcMessage.ReadAsync(new MemoryStream(message), default);
        Assert.Equal(type, read.Type);
        Assert.Equal(content, read.Content);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task An_invalid_sample_is_refused(string name)
    {
        var message = Bytes(Find("invalid", name), "message");

        await Assert.ThrowsAsync<InvalidDataException>(() => PcMessage.ReadAsync(new MemoryStream(message), default));
    }

    [Fact]
    public async Task Another_type_than_expected_is_refused_from_its_header()
    {
        byte[] header = [0, 0, 160, 0, 15];

        await Assert.ThrowsAsync<InvalidDataException>(() => PcMessage.ReadAsync(new MemoryStream(header), default, PcMessageType.Hello));
    }

    [Fact]
    public async Task An_unknown_type_is_skipped()
    {
        byte[] stream = [2, 0, 0, 0, 99, 7, 7, 0, 0, 0, 0, 5];

        Assert.Equal(PcMessageType.Alive, (await PcMessage.ReadAsync(new MemoryStream(stream), default)).Type);
    }

    [Fact]
    public void Values_are_read_from_the_samples()
    {
        Assert.Equal(new PcEnter(0, 0.25), Read("enter").AsEnter);
        Assert.Equal(0.5, Read("edge at the middle").AsFraction);
        Assert.Equal(ScreenEdge.Right, Read("place at the right edge").AsEdge);
        Assert.True(Read("enterReply accepted").AsFlag);
        Assert.Equal(new PcHello(1, "Desk", PcPurpose.Session, "00112233445566778899aabbccddeeff"), PcHello.Read(Read("hello")));
        var (id, report) = Read("report mouse 5 right, 2 up").AsReport;
        Assert.Equal(2, id);
        Assert.Equal(Hid.Mouse(MouseButtons.None, 5, -2), report);
    }

    [Fact]
    public void Written_values_match_the_samples()
    {
        Assert.Equal(Read("hello of a phone").Content,
            PcJson.Write(new PcHello(4, "Phone", PcPurpose.Session, "00112233445566778899aabbccddeeff", DeviceKind.Phone)));
        Assert.Equal("""{"version":4,"name":"Desk","purpose":"session","session":"00112233445566778899aabbccddeeff","kind":"pc"}""",
            System.Text.Encoding.UTF8.GetString(PcJson.Write(new PcHello(4, "Desk", PcPurpose.Session, "00112233445566778899aabbccddeeff"))));
        Assert.Equal(Read("enter").Content, PcJson.Write(new PcEnter(0, 0.25)));
        Assert.Equal(Read("edge at the middle").Content, PcMessage.Fraction(0.5));
    }

    [Theory]
    [InlineData("""{"version":0,"name":"a","purpose":"pair","session":""}""")]
    [InlineData("""{"version":1,"purpose":"pair","session":""}""")]
    [InlineData("""{"version":1,"name":"a","purpose":"other","session":""}""")]
    [InlineData("""{"version":1,"name":"a","purpose":"pair","session":"00112233445566778899aabbccddeeff"}""")]
    [InlineData("""{"version":1,"name":"a","purpose":"session","session":"short"}""")]
    [InlineData("null")]
    [InlineData("[")]
    public void A_wrong_hello_is_refused(string json) =>
        Assert.Throws<InvalidDataException>(() => PcHello.Read(new(PcMessageType.Hello, Encoding.UTF8.GetBytes(json))));

    [Fact]
    public void Digits_match_the_sample_from_both_sides()
    {
        var pairing = Samples.GetProperty("pairing")[0];
        var (idA, idB) = (pairing.GetProperty("fingerprintA").GetString()!, pairing.GetProperty("fingerprintB").GetString()!);
        var (numberA, numberB) = (Bytes(pairing, "numberA"), Bytes(pairing, "numberB"));

        Assert.Equal("009073", Pairing.Digits(idA, numberA, idB, numberB));
        Assert.Equal("009073", Pairing.Digits(idB, numberB, idA, numberA));
        Assert.Equal(Bytes(pairing, "hashA"), SHA256.HashData(numberA));
    }

    [Fact]
    public void An_announcement_gives_a_nearby_pc()
    {
        var id = new string('a', 64);
        var datagram = PcJson.Write(Announcement.For(id, "Desk\n1", 5000));

        Assert.Equal(new NearbyPc(id, "Desk1", "192.0.2.7", 5000), Announcement.Read(datagram, IPAddress.Parse("192.0.2.7")));
    }

    [Theory]
    [InlineData("other", 1, 64, 5000)]
    [InlineData("lazy-control", 0, 64, 5000)]
    [InlineData("lazy-control", 1, 63, 5000)]
    [InlineData("lazy-control", 1, 64, 0)]
    [InlineData("lazy-control", 1, 64, 65536)]
    public void A_wrong_announcement_is_ignored(string app, int version, int idLength, int port) =>
        Assert.Null(Announcement.Read(PcJson.Write(new Announcement(app, version, new string('a', idLength), "Desk", port)), IPAddress.Loopback));

    [Fact]
    public void Nearby_pcs_expire_and_leave_out_this_pc()
    {
        var now = 0L;
        var list = new NearbyList("own", () => now);

        Assert.False(list.Hear(new("own", "Me", "a", 1)));
        Assert.True(list.Hear(new("other", "Desk", "a", 1)));
        Assert.False(list.Hear(new("other", "Desk", "a", 1)));
        Assert.True(list.Hear(new("other", "Desk", "b", 1)));
        now = 10_000;
        Assert.False(list.Expire());
        now = 10_001;
        Assert.True(list.Expire());
        Assert.Empty(list.All);
    }

    [Fact]
    public void Nearby_pcs_are_limited()
    {
        var list = new NearbyList("own", () => 0);
        for (var i = 0; i < 80; i++) list.Hear(new($"{i}", "Desk", "a", 1));

        Assert.Equal(64, list.All.Count);
    }

    [Theory]
    [InlineData("desk", true, "desk", 48610)]
    [InlineData(" 192.0.2.7:5000 ", true, "192.0.2.7", 5000)]
    [InlineData("::1", true, "::1", 48610)]
    [InlineData("desk:0", false, "", 0)]
    [InlineData("desk:x", false, "", 0)]
    [InlineData("a b", false, "", 0)]
    [InlineData("", false, "", 0)]
    public void An_address_is_read(string text, bool isValid, string host, int port)
    {
        Assert.Equal(isValid, PcNetwork.TryParseHost(text, out var readHost, out var readPort));
        if (isValid) Assert.Equal((host, port), (readHost, readPort));
    }

    private static PcMessage Read(string name)
    {
        var sample = Find("messages", name);
        return new((PcMessageType)sample.GetProperty("type").GetByte(), Bytes(sample, "content"));
    }

    private static JsonElement Find(string list, string name) =>
        Samples.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    private static byte[] Bytes(JsonElement sample, string property) => Convert.FromHexString(sample.GetProperty(property).GetString()!);

    private static TheoryData<string> Names(string list) =>
        new(Samples.GetProperty(list).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!));

    private static string FindSamples()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "protocol", "pc-link-samples.json"))) folder = folder.Parent;
        return Path.Combine(folder.FullName, "protocol", "pc-link-samples.json");
    }
}
