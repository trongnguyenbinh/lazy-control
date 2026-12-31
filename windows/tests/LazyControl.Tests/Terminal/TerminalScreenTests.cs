using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalScreenTests
{
    private readonly ManualClock _clock = new();
    private readonly TerminalScreen _screen;

    public TerminalScreenTests() => _screen = new(20, 5, _clock);

    [Fact]
    public void Lines_stand_below_each_other()
    {
        _screen.Feed("PS C:\\> dir\r\nDocuments\r\n");

        Assert.Equal(["PS C:\\> dir", "Documents", ""], _screen.Lines(3));
        Assert.Equal((0, 2), _screen.Cursor());
    }

    [Fact]
    public void Long_text_goes_on_in_the_next_row_and_is_copied_as_one()
    {
        _screen.Feed("abcdefghijklmnopqrst");
        Assert.Equal((19, 0), _screen.Cursor());
        _screen.Feed("uv\r\nx");

        Assert.Equal(["abcdefghijklmnopqrst", "uv", "x"], _screen.Lines(3));
        Assert.Equal("abcdefghijklmnopqrstuv\r\nx", _screen.AllText());
    }

    [Theory]
    [InlineData("abc\rX", "Xbc")]
    [InlineData("abc\b\bX", "aXc")]
    [InlineData("a\tb", "a       b")]
    [InlineData("a\a\0\u000e\u000fb", "ab")]
    [InlineData("50%\r100%", "100%")]
    [InlineData("abcdef\u001b[3DX", "abcXef")]
    [InlineData("a\u001b[3CX", "a   X")]
    [InlineData("abc\u001b[2GX", "aXc")]
    [InlineData("abcdef\u001b[3D\u001b[K", "abc")]
    [InlineData("abcdef\u001b[3D\u001b[1KX", "   Xef")]
    [InlineData("abcdef\u001b[2KX", "      X")]
    [InlineData("abcdef\r\u001b[2P", "cdef")]
    [InlineData("abcdef\r\u001b[2@X", "X abcdef")]
    [InlineData("abcdef\r\u001b[2X", "  cdef")]
    [InlineData("abcdef\u001b[1;3HX", "abXdef")]
    [InlineData("abcdef\u001b[;fX", "Xbcdef")]
    [InlineData("ab\u001b7cd\u001b8X", "abXd")]
    [InlineData("ab\u001b[scd\u001b[uX", "abXd")]
    [InlineData("\u001b(0lqk\u001b(Bq", "┌─┐q")]
    [InlineData("a\u001b[2Ib\u001b[2ZX", "a       X       b")]
    [InlineData("\u001b[3g\ta", "                   a")]
    [InlineData("\u001b[3g\u001b[5G\u001bH\r\ta", "    a")]
    public void One_row_is_edited(string output, string expected)
    {
        _screen.Feed(output);

        Assert.Equal(expected, _screen.Line(0));
    }

    [Theory]
    [InlineData("\u001b[2;3HX", "a,b X,c,d,e")]
    [InlineData("\u001b[3dX", "a,b,cX,d,e")]
    [InlineData("\u001b[2;1H\u001b[J", "a,,,,")]
    [InlineData("\u001b[2;1H\u001b[1J", ",,c,d,e")]
    [InlineData("\u001b[2J", ",,,,")]
    [InlineData("\u001b[2;1H\u001b[L", "a,,b,c,d")]
    [InlineData("\u001b[2;1H\u001b[2M", "a,d,e,,")]
    [InlineData("\u001b[S", "b,c,d,e,")]
    [InlineData("\u001b[2T", ",,a,b,c")]
    [InlineData("\u001b[H\u001bMX", "X,a,b,c,d")]
    [InlineData("\u001b[2;4r\u001b[4;1H\nX", "a,c,d,X,e")]
    [InlineData("\u001b[2;4r\u001b[2;1H\u001bM", "a,,b,c,e")]
    [InlineData("\u001b[2;4r\u001b[2;1H\u001b[M", "a,c,d,,e")]
    [InlineData("\u001b[2;4r\u001b[S", "a,c,d,,e")]
    [InlineData("\u001b[2;4r\u001b[5;1H\nX", "a,b,c,d,X")]
    [InlineData("\u001b[3;1H\u001b[9AX", "X,b,c,d,e")]
    [InlineData("\u001b[2;1H\u001b[9BX", "a,b,c,d,X")]
    [InlineData("\u001b[1;5H\u001b[2EX", "a,b,X,d,e")]
    [InlineData("\u001b[5;5H\u001b[FX", "a,b,c,X,e")]
    [InlineData("\u001b[4;2r\u001b[5;1HX", "a,b,c,d,X")]
    [InlineData("\u001bcX", "X,,,,")]
    [InlineData("\u001b[2;3r\u001b[!p\u001b[5;1H\nX", "b,c,d,e,X")]
    public void The_screen_is_edited(string output, string expected)
    {
        _screen.Feed("a\r\nb\r\nc\r\nd\r\ne");
        _screen.Feed(output);

        Assert.Equal(expected, string.Join(',', _screen.Lines(5)));
    }

    [Fact]
    public void Styles_are_kept_with_the_text()
    {
        _screen.Feed("a\u001b[1;4;31;42mb\u001b[7mc\u001b[22;24;27;39;49md\u001b[95;103me\u001b[mf");

        Assert.Equal(
        [
            new("a", default, 1), new("b", new(1, 2, isBold: true, isUnderlined: true), 1), new("c", new(1, 2, true, true, true), 1),
            new("d", default, 1), new("e", new(13, 11), 1), new("f", default, 1)
        ], _screen.Spans(0));
    }

    [Theory]
    [InlineData("38;5;9", 9)]
    [InlineData("38;5;196", 1)]
    [InlineData("38;5;21", 4)]
    [InlineData("38;5;232", 0)]
    [InlineData("38;5;255", 15)]
    [InlineData("38;2;255;255;255", 15)]
    [InlineData("38;2;0;0;0", 0)]
    [InlineData("38;2;20;160;15", 2)]
    [InlineData("58;5;1;32", 2)]
    [InlineData("58;2;1;4;7;32", 2)]
    [InlineData("38;5;256", null)]
    [InlineData("38;2;256;0;0", null)]
    [InlineData("38;5", null)]
    [InlineData("38;9;1;1", null)]
    [InlineData("38:5:9", null)]
    public void More_colours_become_the_nearest_of_16(string numbers, int? expected)
    {
        _screen.Feed($"\u001b[{numbers}ma");

        Assert.Equal(new TerminalStyle(expected), _screen.Spans(0)[0].Style);
    }

    [Fact]
    public void Erased_cells_take_the_background()
    {
        _screen.Feed("abc\u001b[44m\u001b[2G\u001b[K");
        Assert.Equal([new("a", default, 1), new(new(' ', 19), new(null, 4), 19)], _screen.Spans(0));

        _screen.Feed("\u001b[m\u001b[5Gx");
        Assert.Equal([new("a", default, 1), new("   ", new(null, 4), 3), new("x", default, 1), new(new(' ', 15), new(null, 4), 15)], _screen.Spans(0));
        Assert.Equal("a   x", _screen.Line(0));
    }

    [Theory]
    [InlineData("Tiếng Việt được gõ", "Tiếng Việt được gõ")]
    [InlineData("Vie\u0323\u0302t", "Vie\u0323\u0302t")]
    public void Vietnamese_takes_one_cell_for_each_letter(string text, string expected)
    {
        _screen.Feed(text + "|");

        Assert.Equal(expected + "|", _screen.Line(0));
        Assert.Equal(text.Normalize().Length + 1, _screen.CursorColumn);
    }

    [Fact]
    public void Precomposed_letters_and_combining_marks_are_edited_alike()
    {
        _screen.Feed("Việt\b\bX\r\nVie\u0323\u0302t\b\bX");

        Assert.Equal(["ViXt", "ViXt"], _screen.Lines(2));
    }

    [Fact]
    public void A_mark_at_the_edge_belongs_to_the_last_letter()
    {
        _screen.Feed("abcdefghijklmnopqrse\u0301x");

        Assert.Equal(["abcdefghijklmnopqrse\u0301", "x"], _screen.Lines(2));
    }

    [Fact]
    public void A_mark_without_a_letter_is_dropped()
    {
        _screen.Feed("\u0301a");

        Assert.Equal("a", _screen.Line(0));
    }

    [Fact]
    public void One_cell_takes_at_most_8_marks()
    {
        _screen.Feed("e" + new string('\u0301', 5000) + "x");

        Assert.Equal("e" + new string('\u0301', 8) + "x", _screen.Line(0));
        Assert.Equal(2, _screen.CursorColumn);
    }

    [Fact]
    public void Wide_letters_take_two_cells()
    {
        _screen.Feed("中文한😀a");

        Assert.Equal(9, _screen.CursorColumn);
        Assert.Equal([new("中", default, 2), new("文", default, 2), new("한", default, 2), new("😀", default, 2), new("a", default, 1)], _screen.Spans(0));
    }

    [Fact]
    public void A_wide_letter_is_not_cut_at_the_edge()
    {
        _screen.Feed("abcdefghijklmnopqrs中b");

        Assert.Equal(["abcdefghijklmnopqrs", "中b"], _screen.Lines(2));
        Assert.Equal("abcdefghijklmnopqrs中b", _screen.AllText());
    }

    [Theory]
    [InlineData("中文\u001b[2GX", " X文")]
    [InlineData("中文\u001b[1GX", "X 文")]
    [InlineData("中文\u001b[2G\u001b[P", " 文")]
    [InlineData("中文\u001b[2G\u001b[@", "   文")]
    [InlineData("中文\u001b[2G\u001b[X", "  文")]
    [InlineData("中文\u001b[4G\u001b[K", "中")]
    [InlineData("中文\u001b[2G中", " 中")]
    [InlineData("中文\u001b[2G\u0301x", " x文")]
    public void Half_a_wide_letter_becomes_a_space(string output, string expected)
    {
        _screen.Feed(output);

        Assert.Equal(expected, _screen.Line(0));
    }

    [Fact]
    public void Insertion_that_pushes_half_a_wide_letter_out_leaves_no_half()
    {
        _screen.Feed("abcdefghijklmnopqr中\r\u001b[@");

        Assert.Equal(" abcdefghijklmnopqr", _screen.Line(0));
        Assert.All(_screen.Spans(0), span => Assert.Equal(span.Text.Length, span.Cells));
    }

    [Fact]
    public void A_full_screen_program_has_its_own_screen()
    {
        _screen.Feed("before\u001b[31m\u001b[?1049h\u001b[H\u001b[mediting\r\n\n\n\n\n\n\n");
        Assert.True(_screen.IsFullScreen);
        Assert.Equal(0, _screen.FirstScreenLine);
        _screen.Feed("\u001b[?1049h\u001b[?1049lX");

        Assert.False(_screen.IsFullScreen);
        Assert.Equal("beforeX", _screen.Line(0));
        Assert.Equal(new TerminalStyle(1), _screen.Spans(0)[^1].Style);
    }

    [Fact]
    public void Modes_are_followed()
    {
        Assert.Equal((true, false), (_screen.IsCursorVisible, _screen.UsesApplicationKeys));
        _screen.Feed("\u001b[?25l\u001b[?1h");
        Assert.Equal((false, true), (_screen.IsCursorVisible, _screen.UsesApplicationKeys));
        _screen.Feed("\u001b[?1;25l\u001b[?25h");
        Assert.Equal((true, false), (_screen.IsCursorVisible, _screen.UsesApplicationKeys));
    }

    [Fact]
    public void Rows_that_leave_the_screen_go_to_the_scrollback()
    {
        _screen.Feed(string.Join("\r\n", Enumerable.Range(1, 8)));

        Assert.Equal((0L, 3L), (_screen.FirstLine, _screen.FirstScreenLine));
        Assert.Equal("1", _screen.LineAt(0).Spans[0].Text);
        Assert.Equal(["4", "5", "6", "7", "8"], _screen.Lines(5));
        Assert.Equal("1\r\n2\r\n3\r\n4\r\n5\r\n6\r\n7\r\n8", _screen.AllText());
    }

    [Fact]
    public void Rows_that_leave_an_area_below_the_top_are_not_kept()
    {
        _screen.Feed("a\r\nb\r\nc\u001b[2;4r\u001b[2S");
        Assert.Equal(0, _screen.FirstScreenLine);

        _screen.Feed("\u001b[1;4r\u001b[S");
        Assert.Equal(1, _screen.FirstScreenLine);
        Assert.Equal("a", _screen.LineAt(0).Spans[0].Text);
    }

    [Fact]
    public void Copied_text_has_no_spaces_at_the_end_of_rows()
    {
        _screen.Feed("abc   \r\ndef");

        Assert.Equal("bc\r\nde", _screen.CopyText(new(0, 1), new(1, 2)));
        Assert.Equal("", _screen.CopyText(new(1, 2), new(0, 1)));
        Assert.Equal("abc\r\ndef\r\n\r\n\r\n", _screen.CopyText(new(-5, 3), new(99, 0)));
    }

    [Fact]
    public void Only_rows_that_changed_are_given()
    {
        _screen.Feed("a\r\nb");
        Assert.Equal([0, 1, 2, 3, 4], _screen.TakeChanges().Rows.Select(row => row.Row));
        Assert.Empty(_screen.TakeChanges().Rows);
        _screen.Feed("c");
        var changes = _screen.TakeChanges();
        Assert.Equal((1, "bc"), (Assert.Single(changes.Rows).Row, changes.Rows[0].Line.Spans[0].Text));
        Assert.Equal((2, 1), (changes.CursorColumn, changes.CursorRow));

        _screen.Feed("\u001b[5;1H\n");
        Assert.Equal([0, 1, 2, 3, 4], _screen.TakeChanges().Rows.Select(row => row.Row));
        _screen.ShowAll();
        Assert.Equal(5, _screen.TakeChanges().Rows.Count);
    }

    [Fact]
    public void A_smaller_screen_drops_empty_rows_first_and_keeps_the_cursor()
    {
        _screen.Resize(30, 8);
        _screen.Feed("1\r\n2\r\n3\r\n4\r\n5\r\n6");
        _screen.Resize(20, 5);

        Assert.Equal(["2", "3", "4", "5", "6"], _screen.Lines(5));
        Assert.Equal((1, 4), _screen.Cursor());
        Assert.Equal("1", _screen.LineAt(0).Spans[0].Text);
        _screen.Resize(20, 7);
        Assert.Equal(["2", "3", "4", "5", "6", "", ""], _screen.Lines(7));
        Assert.Equal((1, 4), _screen.Cursor());
    }

    [Theory]
    [InlineData("\u001b[?1049h", "\u001b[?1049l")]
    [InlineData("\u001b7", "\u001b8")]
    public void A_saved_cursor_stays_at_its_line_when_rows_leave_a_smaller_screen(string save, string restore)
    {
        var screen = new TerminalScreen(80, 30, _clock);
        screen.Feed(string.Join("\r\n", Enumerable.Range(1, 25)) + "\u001b[5A" + save);
        screen.Resize(80, 15);
        screen.Feed(restore + "X");

        Assert.Equal("20X", screen.Line(screen.CursorRow));
    }

    [Fact]
    public void A_saved_cursor_whose_line_left_the_screen_comes_back_in_the_first_row()
    {
        _screen.Resize(20, 8);
        _screen.Feed("\u001b[2;3H\u001b7\u001b[8;1Hlast");
        _screen.Resize(20, 5);
        _screen.Feed("\u001b8");

        Assert.Equal((2, 0), _screen.Cursor());
    }

    [Fact]
    public void A_smaller_screen_with_the_cursor_at_the_top_cuts_the_rows_below()
    {
        _screen.Resize(20, 8);
        _screen.Feed("1\r\n2\r\n3\r\n4\r\n5\r\n6\r\n7\r\n8\u001b[2;1H");
        _screen.Resize(20, 5);

        Assert.Equal(["2", "3", "4", "5", "6"], _screen.Lines(5));
        Assert.Equal((0, 0), _screen.Cursor());
    }

    [Fact]
    public void Rows_are_cut_without_new_line_breaks()
    {
        _screen.Resize(30, 5);
        _screen.Feed("\u001b[2;4rabcdefghijklmnopqrs中xyz");
        _screen.Resize(20, 5);

        Assert.Equal(["abcdefghijklmnopqrs", ""], _screen.Lines(2));
        Assert.Equal((19, 0), _screen.Cursor());
        _screen.Feed("\u001b[5;1H\nx");
        Assert.Equal("x", _screen.Line(4));
        _screen.Resize(40, 5);
        _screen.Feed("\u001b[2;1H" + new string('y', 40));
        Assert.Equal(new string('y', 40), _screen.Line(1));
    }

    [Theory]
    [InlineData(19, 5)]
    [InlineData(501, 5)]
    [InlineData(20, 4)]
    [InlineData(20, 201)]
    public void Other_sizes_are_refused(int columns, int rows)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _screen.Resize(columns, rows));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerminalScreen(columns, rows, _clock));
    }

    [Fact]
    public void Broken_text_is_shown_with_the_replacement_character()
    {
        _screen.Read([(byte)'a', 0xff, 0xe1, 0xbb, (byte)'b', 0xc0, 0x80, 0xed, 0xa0, 0x80, (byte)'c']);

        Assert.Equal("a\ufffd\ufffdb\ufffd\ufffd\ufffd\ufffd\ufffdc", _screen.Line(0));
    }

    [Fact]
    public void Screen_and_value_have_no_content_in_their_text()
    {
        _screen.Feed("secret");

        Assert.DoesNotContain("secret", _screen.ToString());
        Assert.DoesNotContain("secret", _screen.TakeChanges().ToString());
        Assert.DoesNotContain("secret", _screen.Spans(0)[0].ToString());
        Assert.DoesNotContain("secret", _screen.LineAt(0).ToString());
    }
}
