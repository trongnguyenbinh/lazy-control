using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Phones;

public sealed class PhoneSampleTests
{
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Messages => Names(Samples.GetProperty("phoneMessages"));
    public static TheoryData<string> Invalid => Names(Samples.GetProperty("phoneInvalid"));
    public static TheoryData<string> Accepted => Names(Samples.GetProperty("clipboard").GetProperty("accepted"));
    public static TheoryData<string> Refused => Names(Samples.GetProperty("clipboard").GetProperty("refused"));

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task EachMessageIsReadAndWritten(string name)
    {
        var sample = Find(Samples.GetProperty("phoneMessages"), name);
        var (type, content, message) = ((PcMessageType)sample.GetProperty("type").GetByte(), Bytes(sample, "content"), Bytes(sample, "message"));
        var read = await PcMessage.ReadAsync(new MemoryStream(message), CancellationToken.None);
        Assert.Equal(type, read.Type);
        Assert.Equal(content, read.Content);
        Assert.Equal(message, PcMessage.Pack(type, content));
    }

    [Theory]
    [InlineData("clipboardOn on", true)]
    [InlineData("clipboardOn off", false)]
    public async Task ClipboardOnIsMessage29(string name, bool isOn)
    {
        var read = await PcMessage.ReadAsync(new MemoryStream(Bytes(Find(Samples.GetProperty("phoneMessages"), name), "message")), CancellationToken.None);
        Assert.Equal(29, (int)read.Type);
        Assert.Equal(isOn, read.AsFlag);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task EachInvalidMessageIsRefused(string name) => Assert.ThrowsAsync<InvalidDataException>(() =>
        PcMessage.ReadAsync(new MemoryStream(Bytes(Find(Samples.GetProperty("phoneInvalid"), name), "message")), CancellationToken.None));

    [Theory]
    [MemberData(nameof(Accepted))]
    public void AcceptedContentIsTakenUnchanged(string name)
    {
        var sample = Message(Find(Samples.GetProperty("clipboard").GetProperty("accepted"), name));
        var content = ClipboardContent.Read(sample);
        Assert.Equal(sample.Type, content.Type);
        Assert.Equal(sample.Content, content.Bytes);
    }

    [Theory]
    [MemberData(nameof(Refused))]
    public void RefusedContentIsAnErrorThatDoesNotShowIt(string name)
    {
        var error = Assert.Throws<InvalidDataException>(() => ClipboardContent.Read(Message(Find(Samples.GetProperty("clipboard").GetProperty("refused"), name))));
        Assert.Null(error.InnerException);
    }

    [Fact]
    public void AMessageAboveType70IsStillSkipped() => Assert.False(Enum.IsDefined((PcMessageType)71));

    private static PcMessage Message(JsonElement sample) => new((PcMessageType)sample.GetProperty("type").GetByte(), Bytes(sample, "content"));

    private static byte[] Bytes(JsonElement sample, string field) => Convert.FromHexString(sample.GetProperty(field).GetString()!);

    private static JsonElement Find(JsonElement list, string name) => list.EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    private static TheoryData<string> Names(JsonElement list) => [.. list.EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];
}
