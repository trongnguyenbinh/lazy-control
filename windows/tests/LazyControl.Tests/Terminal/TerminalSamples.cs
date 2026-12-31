using System.Text.Json;
using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

internal static class TerminalSamples
{
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Names(string list) =>
        [.. Samples.GetProperty(list).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];

    public static JsonElement Find(string list, string name) =>
        Samples.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name);

    public static byte[] Content(string name) => Convert.FromHexString(Find("terminalMessages", name).GetProperty("content").GetString()!);

    public static Task<PcMessage> ReadAsync(string name) => ReadAsync(Find("terminalMessages", name).GetProperty("message"));

    public static Task<PcMessage> ReadAsync(JsonElement message) =>
        PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(message.GetString()!)), CancellationToken.None);
}
