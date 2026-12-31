using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Notices;

internal static class Samples
{
    private static readonly JsonElement All =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Names(string list) =>
        [.. All.GetProperty(list).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];

    public static JsonElement Find(string list, string name) =>
        All.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    public static byte[] Bytes(string list, string name, string field) => Convert.FromHexString(Find(list, name).GetProperty(field).GetString()!);

    public static Task<PcMessage> ReadAsync(string list, string name) =>
        PcMessage.ReadAsync(new MemoryStream(Bytes(list, name, "message")), CancellationToken.None);

    public static async Task IsReadAndWrittenAsync(string list, string name)
    {
        var read = await ReadAsync(list, name);
        Assert.Equal(Find(list, name).GetProperty("type").GetInt32(), (int)read.Type);
        Assert.Equal(Bytes(list, name, "content"), read.Content);
        Assert.Equal(Bytes(list, name, "message"), PcMessage.Pack(read.Type, read.Content));
    }
}
