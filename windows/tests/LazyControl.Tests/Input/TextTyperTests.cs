using System.Text;
using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class TextTyperTests
{
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("tiếng Việt", "tieesng Vieejt")]
    [InlineData("người", "nguwowfi")]
    [InlineData("Đường đi", "DDuwowfng ddi")]
    [InlineData("ậ ẵ ổ", "aaj awx oor")]
    public void Vietnamese_becomes_telex(string text, string expected) =>
        Assert.Equal(expected, TextTyper.ToTelex(text, out _));

    [Theory]
    [InlineData("aáàảãạ", "a", "A")]
    [InlineData("ăắằẳẵặ", "aw", "Aw")]
    [InlineData("âấầẩẫậ", "aa", "AA")]
    [InlineData("eéèẻẽẹ", "e", "E")]
    [InlineData("êếềểễệ", "ee", "EE")]
    [InlineData("iíìỉĩị", "i", "I")]
    [InlineData("oóòỏõọ", "o", "O")]
    [InlineData("ôốồổỗộ", "oo", "OO")]
    [InlineData("ơớờởỡợ", "ow", "Ow")]
    [InlineData("uúùủũụ", "u", "U")]
    [InlineData("ưứừửữự", "uw", "Uw")]
    [InlineData("yýỳỷỹỵ", "y", "Y")]
    public void Every_vowel_and_tone_is_typed(string vowels, string lower, string upper)
    {
        string[] tones = ["", "s", "f", "r", "x", "j"];
        for (var i = 0; i < 6; i++)
        {
            foreach (var form in new[] { NormalizationForm.FormC, NormalizationForm.FormD })
            {
                var vowel = vowels.Normalize(NormalizationForm.FormC)[i].ToString();
                Assert.Equal(lower + tones[i], TextTyper.ToTelex(vowel.Normalize(form), out var skipped));
                Assert.Equal(0, skipped);
                Assert.Equal(upper + tones[i], TextTyper.ToTelex(vowel.ToUpperInvariant().Normalize(form), out skipped));
                Assert.Equal(0, skipped);
            }
        }
    }

    [Theory]
    [InlineData("a≠b", "ab")]
    [InlineData("Peña", "Pea")]
    [InlineData("aĉ", "a")]
    [InlineData("ά", "")]
    [InlineData("й", "")]
    [InlineData("ü", "")]
    [InlineData("ĭ", "")]
    [InlineData("한", "")]
    [InlineData("a😀", "a")]
    [InlineData("a\u0301\u0300", "")]
    public void Untypable_character_is_skipped_and_counted_once(string text, string expected)
    {
        Assert.Equal(expected, TextTyper.ToTelex(text, out var skipped));
        Assert.Equal(1, skipped);
    }

    [Theory]
    [InlineData("‘a’ “b”", "'a' \"b\"")]
    [InlineData("a–b—c…", "a-b-c...")]
    [InlineData("a\u00A0b", "a b")]
    [InlineData("a\rb\r\nc\nd", "a\nb\nc\nd")]
    public void Typographic_characters_become_ascii(string text, string expected)
    {
        Assert.Equal(expected, TextTyper.ToTelex(text, out var skipped));
        Assert.Equal(0, skipped);
    }

    [Fact]
    public void Each_character_is_pressed_and_released()
    {
        var reports = TextTyper.ReportsFor("Aa\r\n", out var skipped);

        byte[][] expected =
        [
            [0x02, 0, 0x04, 0, 0, 0, 0, 0],
            [0, 0, 0, 0, 0, 0, 0, 0],
            [0, 0, 0x04, 0, 0, 0, 0, 0],
            [0, 0, 0, 0, 0, 0, 0, 0],
            [0x02, 0, 0x28, 0, 0, 0, 0, 0],
            [0, 0, 0, 0, 0, 0, 0, 0]
        ];
        Assert.Equal(expected, reports);
        Assert.Equal(0, skipped);
    }

    [Fact]
    public void No_character_throws()
    {
        for (var c = 0; c <= 0xFFFF; c++) TextTyper.ReportsFor($"a{(char)c}\u0301", out _);

        Assert.Equal("a", TextTyper.ToTelex("a\uFFFE", out var skipped));
        Assert.Equal(1, skipped);
        Assert.Equal("a", TextTyper.ToTelex("a\uD83D", out skipped));
        Assert.Equal(1, skipped);
    }

    [Fact]
    public void Long_text_is_cut_between_characters()
    {
        Assert.Equal(10000, TextTyper.ReportsFor(new string('a', 5001), out var skipped).Count);
        Assert.Equal(0, skipped);
        Assert.Equal(9998, TextTyper.ReportsFor(new string('a', 4999) + "😀b", out skipped).Count);
        Assert.Equal(0, skipped);
    }
}
