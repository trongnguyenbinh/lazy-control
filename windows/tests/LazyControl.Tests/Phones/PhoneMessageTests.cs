using System.Net;
using System.Text;
using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Phones;

public sealed class PhoneMessageTests
{
    private const string Id = "00112233445566778899aabbccddeeff00112233445566778899aabbccddeeff";

    public static TheoryData<string, DeviceKind> Kinds => new()
    {
        { "", DeviceKind.Pc },
        { ",\"kind\":\"pc\"", DeviceKind.Pc },
        { ",\"kind\":\"phone\"", DeviceKind.Phone },
        { ",\"kind\":\"tablet\"", DeviceKind.Pc },
        { ",\"kind\":\"Phone\"", DeviceKind.Pc },
        { ",\"kind\":\"\"", DeviceKind.Pc },
        { ",\"kind\":\"\\ud800\"", DeviceKind.Pc },
        { ",\"kind\":1", DeviceKind.Pc },
        { ",\"kind\":true", DeviceKind.Pc },
        { ",\"kind\":null", DeviceKind.Pc },
        { ",\"kind\":[\"phone\"]", DeviceKind.Pc },
        { ",\"kind\":{\"kind\":\"phone\"}", DeviceKind.Pc }
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void HelloTellsTheKind(string field, DeviceKind expected)
    {
        var json = "{\"version\":4,\"name\":\"Other\",\"purpose\":\"pair\",\"session\":\"\"" + field + "}";
        Assert.Equal(expected, PcHello.Read(new(PcMessageType.Hello, Encoding.UTF8.GetBytes(json))).Kind);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void TheAnnouncementTellsTheKind(string field, DeviceKind expected)
    {
        var json = "{\"app\":\"lazy-control\",\"version\":4,\"id\":\"" + Id + "\",\"name\":\"Other\",\"port\":48610" + field + "}";
        Assert.Equal(expected, Announcement.Read(Encoding.UTF8.GetBytes(json), IPAddress.Loopback)!.Kind);
    }

    [Fact]
    public void ThisPcAnnouncesVersion4AndThatItIsAPc()
    {
        var announcement = JsonSerializer.Deserialize<JsonElement>(PcJson.Write(Announcement.For(Id, "Desk", 48610)));
        Assert.Equal(4, announcement.GetProperty("version").GetInt32());
        Assert.Equal("pc", announcement.GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData("hello", DeviceKind.Pc)]
    [InlineData("hello of a phone", DeviceKind.Phone)]
    [InlineData("hello with an unknown kind", DeviceKind.Pc)]
    public void TheSamplesHaveTheirKind(string name, DeviceKind expected)
    {
        var samples = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;
        var sample = samples.GetProperty("messages").EnumerateArray().Single(entry => entry.GetProperty("name").GetString() == name);
        var content = Convert.FromHexString(sample.GetProperty("content").GetString()!);
        Assert.Equal(expected, PcHello.Read(new(PcMessageType.Hello, content)).Kind);
    }
}
