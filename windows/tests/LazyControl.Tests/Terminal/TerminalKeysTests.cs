using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalKeysTests
{
    [Theory]
    [InlineData("Enter", TerminalModifiers.None, "0d")]
    [InlineData("Tab", TerminalModifiers.None, "09")]
    [InlineData("Tab", TerminalModifiers.Shift, "1b5b5a")]
    [InlineData("Escape", TerminalModifiers.None, "1b")]
    [InlineData("Backspace", TerminalModifiers.None, "7f")]
    [InlineData("Backspace", TerminalModifiers.Control, "08")]
    [InlineData("Backspace", TerminalModifiers.Alt, "1b7f")]
    [InlineData("ArrowUp", TerminalModifiers.None, "1b5b41")]
    [InlineData("ArrowDown", TerminalModifiers.None, "1b5b42")]
    [InlineData("ArrowRight", TerminalModifiers.None, "1b5b43")]
    [InlineData("ArrowLeft", TerminalModifiers.None, "1b5b44")]
    [InlineData("ArrowLeft", TerminalModifiers.Control, "1b5b313b3544")]
    [InlineData("ArrowUp", TerminalModifiers.Control | TerminalModifiers.Shift | TerminalModifiers.Alt, "1b5b313b3841")]
    [InlineData("Home", TerminalModifiers.None, "1b5b48")]
    [InlineData("End", TerminalModifiers.None, "1b5b46")]
    [InlineData("Insert", TerminalModifiers.None, "1b5b327e")]
    [InlineData("Delete", TerminalModifiers.None, "1b5b337e")]
    [InlineData("Delete", TerminalModifiers.Control, "1b5b333b357e")]
    [InlineData("PageUp", TerminalModifiers.None, "1b5b357e")]
    [InlineData("PageDown", TerminalModifiers.None, "1b5b367e")]
    [InlineData("F1", TerminalModifiers.None, "1b4f50")]
    [InlineData("F4", TerminalModifiers.None, "1b4f53")]
    [InlineData("F5", TerminalModifiers.None, "1b5b31357e")]
    [InlineData("F6", TerminalModifiers.None, "1b5b31377e")]
    [InlineData("F10", TerminalModifiers.None, "1b5b32317e")]
    [InlineData("F11", TerminalModifiers.None, "1b5b32337e")]
    [InlineData("F12", TerminalModifiers.None, "1b5b32347e")]
    [InlineData("F1", TerminalModifiers.Shift, "1b5b313b3250")]
    [InlineData("c", TerminalModifiers.Control, "03")]
    [InlineData("C", TerminalModifiers.Control, "03")]
    [InlineData("k", TerminalModifiers.Control, "0b")]
    [InlineData("K", TerminalModifiers.Control | TerminalModifiers.Shift, "0b")]
    [InlineData("z", TerminalModifiers.Control, "1a")]
    [InlineData(" ", TerminalModifiers.Control, "00")]
    [InlineData("[", TerminalModifiers.Control, "1b")]
    [InlineData("\\", TerminalModifiers.Control, "1c")]
    [InlineData("]", TerminalModifiers.Control, "1d")]
    [InlineData("_", TerminalModifiers.Control | TerminalModifiers.Shift, "1f")]
    [InlineData("b", TerminalModifiers.Alt, "1b62")]
    [InlineData("đ", TerminalModifiers.Alt, "1bc491")]
    public void A_key_becomes_its_bytes(string key, TerminalModifiers modifiers, string expected) =>
        Assert.Equal(expected, Convert.ToHexStringLower(TerminalKeys.BytesOf(key, modifiers, usesApplicationKeys: false)!));

    [Theory]
    [InlineData("ArrowUp", TerminalModifiers.None, "1b4f41")]
    [InlineData("End", TerminalModifiers.None, "1b4f46")]
    [InlineData("ArrowUp", TerminalModifiers.Control, "1b5b313b3541")]
    [InlineData("Delete", TerminalModifiers.None, "1b5b337e")]
    public void Arrows_have_another_form_when_the_program_asks(string key, TerminalModifiers modifiers, string expected) =>
        Assert.Equal(expected, Convert.ToHexStringLower(TerminalKeys.BytesOf(key, modifiers, usesApplicationKeys: true)!));

    [Theory]
    [InlineData("a", TerminalModifiers.None)]
    [InlineData("A", TerminalModifiers.Shift)]
    [InlineData("ệ", TerminalModifiers.None)]
    [InlineData("ệ", TerminalModifiers.Control)]
    [InlineData("@", TerminalModifiers.Control | TerminalModifiers.Alt)]
    [InlineData("q", TerminalModifiers.Control | TerminalModifiers.Alt)]
    [InlineData("Process", TerminalModifiers.None)]
    [InlineData("Dead", TerminalModifiers.Alt)]
    [InlineData("Shift", TerminalModifiers.Shift)]
    [InlineData("F13", TerminalModifiers.None)]
    [InlineData("F0", TerminalModifiers.None)]
    [InlineData("\u001b", TerminalModifiers.Alt)]
    [InlineData("", TerminalModifiers.Alt)]
    public void Other_keys_send_nothing_by_themselves(string key, TerminalModifiers modifiers) =>
        Assert.Null(TerminalKeys.BytesOf(key, modifiers, usesApplicationKeys: false));

    [Theory]
    [InlineData("C", TerminalModifiers.Control | TerminalModifiers.Shift, TerminalCommand.Copy)]
    [InlineData("Insert", TerminalModifiers.Control, TerminalCommand.Copy)]
    [InlineData("v", TerminalModifiers.Control, TerminalCommand.Paste)]
    [InlineData("V", TerminalModifiers.Control | TerminalModifiers.Shift, TerminalCommand.Paste)]
    [InlineData("Insert", TerminalModifiers.Shift, TerminalCommand.Paste)]
    [InlineData("F6", TerminalModifiers.Control, TerminalCommand.Leave)]
    [InlineData("PageUp", TerminalModifiers.Shift, TerminalCommand.ScrollUp)]
    [InlineData("PageDown", TerminalModifiers.Shift, TerminalCommand.ScrollDown)]
    [InlineData("c", TerminalModifiers.Control, null)]
    [InlineData("Tab", TerminalModifiers.None, null)]
    [InlineData("F6", TerminalModifiers.None, null)]
    public void Some_keys_belong_to_the_window(string key, TerminalModifiers modifiers, TerminalCommand? command)
    {
        Assert.Equal(command, TerminalKeys.CommandOf(key, modifiers));
        if (command is not null) Assert.Null(TerminalKeys.BytesOf(key, modifiers, usesApplicationKeys: false));
    }

    [Fact]
    public void Typed_text_goes_out_precomposed()
    {
        Assert.Equal("Việt", TerminalKeys.Typed("Vie\u0323\u0302t"));
        Assert.Equal(4, TerminalKeys.Typed("Vie\u0323\u0302t").Length);
        Assert.Equal("Tiếng Việt được gõ đúng", TerminalKeys.Typed("Tiếng Việt được gõ đúng"));
    }

    [Fact]
    public void Typed_text_has_no_control_characters_but_enter()
    {
        Assert.Equal("a\rb[31mc", TerminalKeys.Typed("a\r\nb\u001b[31m\u009bc\0"));
        Assert.Equal("a\ufffd", TerminalKeys.Typed("a\ud800"));
        Assert.Equal("a\ufffdb", TerminalKeys.Typed("a\udc00b"));
        Assert.Null(TerminalKeys.BytesOf("\ud800", TerminalModifiers.Alt, usesApplicationKeys: false));
    }

    [Theory]
    [InlineData("a\ufffeb")]
    [InlineData("a\uffffb")]
    [InlineData("a\ufdd0b")]
    [InlineData("a\U0010ffffb")]
    public void Typed_characters_that_unicode_does_not_have_are_replaced(string text) => Assert.Equal("a\ufffdb", TerminalKeys.Typed(text));

    [Theory]
    [InlineData("dir", "dir", 1)]
    [InlineData("echo Tiếng Việt 😀 中文", "echo Tiếng Việt 😀 中文", 1)]
    [InlineData("echo Vie\u0323\u0302t", "echo Vie\u0323\u0302t", 1)]
    public void One_line_is_pasted_directly_and_unchanged(string text, string sent, int lines)
    {
        var paste = TerminalKeys.Paste(text);

        Assert.Equal((sent, sent, lines, false, false), (paste.Text, paste.Shown, paste.Lines, paste.NeedsQuestion, paste.IsTooLong));
    }

    [Theory]
    [InlineData("dir\n", "dir\r", "dir\n", 1)]
    [InlineData("a\r\nb\nc\rd", "a\rb\rc\rd", "a\nb\nc\nd", 4)]
    [InlineData("a\tb", "a\tb", "a[U+0009]b", 1)]
    [InlineData("a\u200bb", "a\u200bb", "a[U+200B]b", 1)]
    [InlineData("a\u202eb", "a\u202eb", "a[U+202E]b", 1)]
    [InlineData("a\u00a0b", "a\u00a0b", "a[U+00A0]b", 1)]
    [InlineData("a\u3164b", "a\u3164b", "a[U+3164]b", 1)]
    [InlineData("a\U000e0041b", "a\U000e0041b", "a[U+E0041]b", 1)]
    [InlineData("a\ufffeb", "a\ufffeb", "a[U+FFFE]b", 1)]
    [InlineData("a\u001b[31mb\u0003\u009b\u007f", "a[31mb", "a[31mb", 1)]
    [InlineData("a\u001b[201~\nb", "a[201~\rb", "a[201~\nb", 2)]
    public void Lines_and_invisible_characters_are_shown_first(string text, string sent, string shown, int lines)
    {
        var paste = TerminalKeys.Paste(text);

        Assert.Equal((sent, shown, lines, true), (paste.Text, paste.Shown, paste.Lines, paste.NeedsQuestion));
    }

    [Fact]
    public void At_most_65536_bytes_are_pasted()
    {
        Assert.False(TerminalKeys.Paste(new string('a', 65536)).IsTooLong);
        Assert.True(TerminalKeys.Paste(new string('a', 65537)).IsTooLong);
        Assert.False(TerminalKeys.Paste(new string('ệ', 21845)).IsTooLong);
        Assert.True(TerminalKeys.Paste(new string('ệ', 21846)).IsTooLong);
        Assert.Equal("", TerminalKeys.Paste(new string('a', 65537)).Text);
    }

    [Fact]
    public void An_empty_paste_sends_nothing()
    {
        Assert.Equal(("", 0), (TerminalKeys.Paste("\0").Text, TerminalKeys.Paste("\0").Lines));
        Assert.False(TerminalKeys.Paste("").NeedsQuestion);
    }

    [Fact]
    public void Pasted_text_is_not_in_the_text_of_the_value() => Assert.DoesNotContain("secret", TerminalKeys.Paste("secret").ToString());
}
