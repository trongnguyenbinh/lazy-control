using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Content;

internal static class ContentSamples
{
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Names(string list, Func<JsonElement, bool>? isWanted = null) =>
        [.. Samples.GetProperty(list).EnumerateArray().Where(isWanted ?? (_ => true)).Select(sample => sample.GetProperty("name").GetString()!)];

    public static JsonElement Find(string list, string name) =>
        Samples.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    public static byte[] Content(string name) => Convert.FromHexString(Find("contentMessages", name).GetProperty("content").GetString()!);

    public static Task<PcMessage> ReadAsync(string name) => ReadAsync("contentMessages", name);

    public static Task<PcMessage> ReadAsync(string list, string name) =>
        PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(Find(list, name).GetProperty("message").GetString()!)), CancellationToken.None);
}
