using System.Text;
using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class ManageMessageTests
{
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string, int, string, string> Messages()
    {
        var data = new TheoryData<string, int, string, string>();
        foreach (var sample in Samples.GetProperty("messages").EnumerateArray())
            data.Add(Text(sample, "name"), sample.GetProperty("type").GetInt32(), Text(sample, "content"), Text(sample, "message"));
        return data;
    }

    public static TheoryData<string, string> Invalid()
    {
        var data = new TheoryData<string, string>();
        foreach (var sample in Samples.GetProperty("invalid").EnumerateArray()) data.Add(Text(sample, "name"), Text(sample, "message"));
        return data;
    }

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task ReadsAndPacksEachSample(string name, int type, string content, string message)
    {
        Assert.NotEmpty(name);
        var read = await ReadAsync(Convert.FromHexString(message));
        Assert.Equal(type, (int)read.Type);
        Assert.Equal(content, Convert.ToHexStringLower(read.Content));
        Assert.Equal(message, Convert.ToHexStringLower(PcMessage.Pack(read.Type, read.Content)));
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public async Task RejectsEachInvalidSample(string name, string message)
    {
        Assert.NotEmpty(name);
        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Convert.FromHexString(message)));
    }

    [Theory]
    [InlineData(24, """{"allowed":null}""")]
    [InlineData(24, """{"allowed":1}""")]
    [InlineData(24, """{"allowed":false,"volume":10,"muted":false}""")]
    [InlineData(24, """{"allowed":true,"locked":false,"ringing":false,"wake":[]}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"ringing":false,"wake":[]}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"wake":[]}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[null]}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":["0a1b2c3d4e5"]}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[],"countdown":0}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[],"countdown":"1"}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[],"battery":50}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[],"volume":50}""")]
    [InlineData(25, "")]
    [InlineData(25, "null")]
    [InlineData(25, """{"action":"mute"}""")]
    [InlineData(25, """{"request":-1,"action":"mute"}""")]
    [InlineData(25, """{"request":2147483648,"action":"mute"}""")]
    [InlineData(25, """{"request":1,"action":null}""")]
    [InlineData(25, """{"request":"1","action":"mute"}""")]
    [InlineData(25, """{"request":1,"action":"volume","value":"5"}""")]
    [InlineData(26, """{"request":"1","result":"accepted"}""")]
    [InlineData(24, """{"allowed":true,"canSleep":true,"locked":false,"ringing":false,"wake":[],"volume":"50","muted":false}""")]
    [InlineData(25, """{"request":1,"action":0}""")]
    [InlineData(25, """{"request":1,"action":"volume","value":-1}""")]
    [InlineData(25, """{"request":1,"action":"volume","value":1.5}""")]
    [InlineData(26, """{"request":1}""")]
    [InlineData(26, """{"result":"accepted"}""")]
    [InlineData(26, """{"request":0,"result":"accepted"}""")]
    [InlineData(26, """{"request":1,"result":0}""")]
    [InlineData(26, """{"request":1,"result":"0"}""")]
    [InlineData(26, """{"request":1,"result":null}""")]
    [InlineData(26, """{"request":1,"result":"refused","reason":0}""")]
    [InlineData(26, """{"request":1,"result":"refused","reason":"other"}""")]
    [InlineData(26, """{"request":1,"result":"failed"}""")]
    [InlineData(26, """{"request":1,"result":"accepted","reason":"busy"}""")]
    [InlineData(26, """{"request":1,"result":"cancelled","reason":"error"}""")]
    public Task RejectsMissingAndWrongFields(int type, string json) =>
        Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Raw(type, Encoding.UTF8.GetBytes(json))));

    [Theory]
    [InlineData(24, 1025)]
    [InlineData(25, 257)]
    [InlineData(26, 129)]
    public async Task RejectsMoreThanTheLargestSize(int type, int size)
    {
        var content = Enumerable.Repeat((byte)' ', size).ToArray();
        await Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync(Raw(type, content)));
        Assert.Throws<InvalidDataException>(() => PcMessage.Pack((PcMessageType)type, content));
    }

    [Theory]
    [InlineData("volume", ManageAction.Volume)]
    [InlineData("mute", ManageAction.Mute)]
    [InlineData("unmute", ManageAction.Unmute)]
    [InlineData("ring", ManageAction.Ring)]
    [InlineData("stopRing", ManageAction.StopRing)]
    [InlineData("lock", ManageAction.Lock)]
    [InlineData("sleep", ManageAction.Sleep)]
    [InlineData("restart", ManageAction.Restart)]
    [InlineData("shutDown", ManageAction.ShutDown)]
    [InlineData("cancel", ManageAction.Cancel)]
    [InlineData("dance", null)]
    [InlineData("Mute", null)]
    [InlineData("1", null)]
    public void KnowsTheNameOfEachAction(string name, ManageAction? expected) => Assert.Equal(expected, ManageCommand.ActionOf(name));

    [Fact]
    public void WritesTheNamesOfTheContract()
    {
        Assert.Equal("""{"request":2,"result":"refused","reason":"notAllowed"}""",
            Encoding.UTF8.GetString(PcJson.Write(new ManageReply(2, ManageResult.Refused, ManageReason.NotAllowed))));
        Assert.Equal("""{"allowed":false}""", Encoding.UTF8.GetString(PcJson.Write(new ManageState(false))));
    }

    private static string Text(JsonElement sample, string field) => sample.GetProperty(field).GetString()!;

    private static byte[] Raw(int type, byte[] content) => [.. BitConverter.GetBytes(content.Length), (byte)type, .. content];

    private static Task<PcMessage> ReadAsync(byte[] message) => PcMessage.ReadAsync(new MemoryStream(message), CancellationToken.None);
}
