using System.Text;
using System.Text.Json;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests.Files.Shared;

public sealed class ShareMessageTests
{
    private const string ReadyJson = """{"state":"ready","name":"Lazy Control Shared","access":"read","user":"DESK\\LazyControl-0123abcd","password":"aB3dEf-Gh4jKm-Np5qRs-Tu6vWx"}""";
    private static readonly JsonElement Samples =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pc-link-samples.json"))).RootElement;

    public static TheoryData<string> Messages => Names("shareMessages");
    public static TheoryData<string> Invalid => Names("shareInvalid");

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Each_sample_is_read(string name)
    {
        var read = await ReadAsync("shareMessages", name);

        Assert.Equal(40, (int)read.Type);
        Assert.Equal(name.StartsWith("share off"), read.AsShare is null);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task Each_invalid_sample_is_refused(string name) => Assert.ThrowsAsync<InvalidDataException>(() => ReadAsync("shareInvalid", name));

    [Fact]
    public async Task The_fields_arrive()
    {
        Assert.Equal(new ShareOffer("Lazy Control Shared", FolderRight.Read, @"DESK\LazyControl-0123abcd", "aB3dEf-Gh4jKm-Np5qRs-Tu6vWx"),
            (await ReadAsync("shareMessages", "share ready to read")).AsShare);
        Assert.Equal(FolderRight.Change, (await ReadAsync("shareMessages", "share ready to change")).AsShare!.Right);
        Assert.Equal(64, (await ReadAsync("shareMessages", "share with a name of 65 characters, the receiver keeps 64")).AsShare!.Name.Length);
    }

    [Fact]
    public void Written_messages_have_the_fields_of_the_contract()
    {
        var offer = new ShareOffer("Lazy Control Shared", FolderRight.Read, @"DESK\LazyControl-0123abcd", "aB3dEf-Gh4jKm-Np5qRs-Tu6vWx");

        Assert.Equal(ReadyJson, Encoding.UTF8.GetString(ShareMessage.Write(offer)));
        Assert.Equal("""{"state":"off"}""", Encoding.UTF8.GetString(ShareMessage.Write(null)));
    }

    [Fact]
    public void A_name_without_visible_characters_becomes_a_question_mark() =>
        Assert.Equal("?", ShareMessage.Parse(Encoding.UTF8.GetBytes(ReadyJson.Replace("Lazy Control Shared", "\\u0007 ")))!.Name);

    [Fact]
    public void Half_a_character_in_a_field_is_not_valid() => Assert.Throws<InvalidDataException>(() =>
        ShareMessage.Parse(Encoding.UTF8.GetBytes(ReadyJson.Replace("Lazy Control Shared", "\\ud800"))));

    [Fact]
    public void The_longest_name_and_password_fit() => Assert.InRange(
        PcMessage.Pack(PcMessageType.Share, ShareMessage.Write(new(new string('ệ', 64), FolderRight.Change, @"DESK\LazyControl-0123abcd", new string('&', 127)))).Length,
        1025, 2048);

    [Fact]
    public void The_password_is_not_in_the_text_of_an_offer() =>
        Assert.DoesNotContain("aB3dEf", ShareMessage.Parse(Encoding.UTF8.GetBytes(ReadyJson))!.ToString());

    private static Task<PcMessage> ReadAsync(string list, string name) => PcMessage.ReadAsync(new MemoryStream(Convert.FromHexString(
        Samples.GetProperty(list).EnumerateArray().Single(sample => sample.GetProperty("name").GetString() == name).GetProperty("message").GetString()!)),
        CancellationToken.None);

    private static TheoryData<string> Names(string list) =>
        [.. Samples.GetProperty(list).EnumerateArray().Select(sample => sample.GetProperty("name").GetString()!)];
}
