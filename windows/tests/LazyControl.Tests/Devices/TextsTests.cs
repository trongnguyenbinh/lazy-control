using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class TextsTests
{
    private readonly Texts _english = Texts.For("en");
    private readonly Texts _vietnamese = Texts.For("vi");

    [Fact]
    public void Both_languages_have_the_same_keys_and_placeholders()
    {
        Assert.Equal(_english.Entries.Keys.Order(), _vietnamese.Entries.Keys.Order());
        Assert.All(_english.Entries, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(_vietnamese[entry.Key]));
            Assert.Equal(entry.Value.Contains("{0}"), _vietnamese[entry.Key].Contains("{0}"));
        });
    }

    [Fact]
    public void Every_message_has_a_text() => Assert.All(Enum.GetValues<MessageId>(),
        id => Assert.NotEmpty(_english.Describe(new StatusMessage(id))));

    [Fact]
    public void Description_contains_the_detail() =>
        Assert.Equal("Could not start: x", _english.Describe(new(MessageId.StartFailed, "x")));

    [Fact]
    public void Detail_is_inserted_as_is() =>
        Assert.Equal("Controlling {0} & co", _english.Format("pill.device", "{0} & co"));

    [Theory]
    [InlineData("vi", "vi")]
    [InlineData("en", "en")]
    [InlineData("fr", "en")]
    [InlineData("../en", "en")]
    [InlineData(null, "en")]
    public void Unknown_language_falls_back_to_English(string? language, string expected) =>
        Assert.Equal(expected, Texts.For(language).Language);
}
