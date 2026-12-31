using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalAttackTests
{
    private const string Escape = "\u001b";
    private readonly ManualClock _clock = new();
    private readonly TerminalScreen _screen;

    public TerminalAttackTests() => _screen = new(80, 24, _clock);

    [Fact]
    public void Two_questions_have_fixed_answers()
    {
        Assert.Equal("\u001b[3;5R", _screen.Feed("\u001b[3;5H\u001b[6n"));
        Assert.Equal("\u001b[?1;0c", _screen.Feed("\u001b[c"));
        Assert.Equal("\u001b[?1;0c", _screen.Feed("\u001b[0c"));
        Assert.Equal("\u001b[1;80R", _screen.Feed("\u001b[H" + new string('a', 80) + "\u001b[6n"));
    }

    [Theory]
    [InlineData("\u001b[5n")]
    [InlineData("\u001b[?6n")]
    [InlineData("\u001b[>c")]
    [InlineData("\u001b[=c")]
    [InlineData("\u001b[1c")]
    [InlineData("\u001bZ")]
    [InlineData("\u0005")]
    [InlineData("\u001b[18t")]
    [InlineData("\u001b[21t")]
    [InlineData("\u001b[>q")]
    [InlineData("\u001b[?1$p")]
    [InlineData("\u001b[1;1;1;1;1;1*y")]
    [InlineData("\u001bP$qm\u001b\\")]
    [InlineData("\u001bP+q544e\u001b\\")]
    [InlineData("\u001b]52;c;?\a")]
    [InlineData("\u001b]10;?\a")]
    [InlineData("\u001b]4;1;?\u001b\\")]
    [InlineData("\u001b[?1004h\u001b[?9001h\u001b[?2004h\u001b[?1000h")]
    public void No_other_question_is_answered_and_none_is_shown(string output)
    {
        Assert.Equal("", _screen.Feed(output));
        Assert.Equal("", _screen.AllText());
        Assert.Equal((0, 0), _screen.Cursor());
    }

    [Fact]
    public void At_most_10_answers_go_out_in_a_second()
    {
        Assert.Equal(10 * 6, _screen.Feed(string.Concat(Enumerable.Repeat("\u001b[6n", 1000))).Length);
        _clock.Advance(0.999);
        Assert.Equal("", _screen.Feed("\u001b[6n\u001b[c"));
        _clock.Advance(0.001);
        Assert.Equal("\u001b[1;1R", _screen.Feed("\u001b[6n"));
    }

    [Theory]
    [InlineData("\u001b]52;c;c2VjcmV0\a")]
    [InlineData("\u001b]0;Another PC\a")]
    [InlineData("\u001b]2;Another PC\u001b\\")]
    [InlineData("\u001b]4;1;rgb:00/00/00\a")]
    [InlineData("\u001b]1337;File=name=eA==:eA==\a")]
    [InlineData("\u001bPq#0;2;0;0;0#0~~\u001b\\")]
    [InlineData("\u001b_Ga=T;eA==\u001b\\")]
    [InlineData("\u001b^text\u001b\\")]
    [InlineData("\u001bXtext\u001b\\")]
    [InlineData("\u001b[8;50;200t")]
    [InlineData("\u001b[?3h")]
    [InlineData("\u001b[5i")]
    [InlineData("\u001b[3J")]
    [InlineData("\u001b[H\u001b[3J\u001b[5;7H")]
    [InlineData("\u001b[4h")]
    [InlineData("\u001b#8")]
    [InlineData("\u001b[2 q")]
    [InlineData("\u001b%G\u001b)0\u001b>\u001b=")]
    public void Sequences_outside_the_list_do_nothing(string output)
    {
        var before = Filled().State();
        _screen.Feed(output);

        Assert.Equal(before, _screen.State());
        Assert.Equal((80, 24), (_screen.Columns, _screen.Rows));
    }

    [Fact]
    public void A_link_is_only_text()
    {
        _screen.Feed("\u001b]8;;https://example.com\u001b\\click\u001b]8;;\u001b\\");

        Assert.Equal([new("click", default, 5)], _screen.Spans(0));
    }

    [Theory]
    [InlineData("\u0018")]
    [InlineData("\u001a")]
    [InlineData("\u001b[m")]
    [InlineData("\a")]
    [InlineData("\u001b\\")]
    public void An_open_title_ends_early(string end)
    {
        _screen.Feed("\u001b]0;title" + end + "visible");

        Assert.Equal("visible", _screen.Line(0));
    }

    [Theory]
    [InlineData("]", 'x', 4094)]
    [InlineData("P", 'x', 4094)]
    [InlineData("_", 'x', 4094)]
    [InlineData("[", '1', 4094)]
    [InlineData("[", ';', 4094)]
    [InlineData("", ' ', 4095)]
    public void A_sequence_ends_after_4096_bytes(string begin, char filling, int count)
    {
        _screen.Feed(Escape + begin + new string(filling, count) + "visible");

        Assert.Equal("visible", _screen.Line(0));
    }

    [Fact]
    public void A_title_in_several_bytes_for_each_letter_ends_after_4096_bytes()
    {
        _screen.Feed("\u001b]" + new string('ệ', 1366));

        Assert.Equal("ệệ", _screen.Line(0));
    }

    [Fact]
    public void A_sequence_with_more_than_32_numbers_is_dropped_up_to_its_end()
    {
        _screen.Feed($"\u001b[{string.Join(';', Enumerable.Repeat("31", 33))}ma");
        Assert.Equal([new("a", default, 1)], _screen.Spans(0));

        _screen.Feed($"\r\u001b[{string.Join(';', Enumerable.Repeat("31", 32))}ma");
        Assert.Equal([new("a", new(1), 1)], _screen.Spans(0));
    }

    [Theory]
    [InlineData("99999999999999999999")]
    [InlineData("2147483648")]
    [InlineData("32768")]
    public void Large_numbers_end_at_the_screen(string number)
    {
        foreach (var final in "ABCDEFGdLMSTPX@IZJKHrfghlmnc") _screen.Feed($"x\u001b[{number}{final}\u001b[{number};{number}{final}\u001b[?{number}{final}");

        Assert.InRange(_screen.CursorColumn, 0, 79);
        Assert.InRange(_screen.CursorRow, 0, 23);
        Assert.InRange(_screen.FirstScreenLine, 0, 200);
    }

    [Theory]
    [InlineData("\u001b[3000000000G", 79, 5)]
    [InlineData("\u001b[3000000000C", 79, 5)]
    [InlineData("\u001b[3000000000d", 10, 23)]
    [InlineData("\u001b[3000000000;3000000000H", 79, 23)]
    public void A_huge_number_goes_to_the_edge(string output, int column, int row)
    {
        _screen.Feed("\u001b[6;11H" + output);

        Assert.Equal((column, row), _screen.Cursor());
    }

    [Theory]
    [InlineData("a\u202eb", "a\ufffdb")]
    [InlineData("a\u2066b\u200bc\u200dd\u00ade\ufefff", "a\ufffdb\ufffdc\ufffdd\ufffde\ufffdf")]
    [InlineData("a\u2028b\u2029c", "a\ufffdb\ufffdc")]
    [InlineData("a\u3164b\u115fc\u2800d", "a\ufffdb\ufffdc\ufffdd")]
    [InlineData("a\U000e0041b", "a\ufffdb")]
    [InlineData("a\ufe0fb\u034fc\U000e0100d", "abcd")]
    [InlineData("a\u009b31mb\u0085c\u009dd", "a31mbcd")]
    [InlineData("a\u007fb", "ab")]
    public void Invisible_characters_are_shown_or_dropped(string output, string expected)
    {
        _screen.Feed(output);

        Assert.Equal(expected, _screen.Line(0));
    }

    [Fact]
    public void Hidden_and_blinking_text_is_shown_as_usual()
    {
        _screen.Feed("\u001b[8;5;2;3mhidden");

        Assert.Equal([new("hidden", default, 6)], _screen.Spans(0));
    }

    [Fact]
    public void The_scrollback_has_at_most_5000_rows()
    {
        for (var line = 0; line < 6000; line++) _screen.Feed($"{line}\r\n");

        Assert.Equal(5000, _screen.FirstScreenLine - _screen.FirstLine);
        Assert.Equal(977, _screen.FirstLine);
        Assert.Equal("977", _screen.LineAt(977).Spans[0].Text);
        Assert.Empty(_screen.LineAt(976).Spans);
        Assert.Empty(_screen.LineAt(9999).Spans);
    }

    [Fact]
    public void The_scrollback_has_at_most_8_MiB()
    {
        _screen.Resize(500, 5);
        var row = Encoding.UTF8.GetBytes(new string('a', 500) + "\r\n");
        for (var line = 0; line < 3000; line++) _screen.Read(row);
        Assert.InRange(_screen.FirstScreenLine - _screen.FirstLine, 900, 1048);

        var marked = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("a" + new string('\u0301', 8), 500)) + "\r\n");
        for (var line = 0; line < 400; line++) _screen.Read(marked);
        Assert.InRange(_screen.FirstScreenLine - _screen.FirstLine, 150, 300);
    }

    [Fact]
    public void Markup_stays_text()
    {
        _screen.Feed("<script>alert(1)</script>&amp;");

        Assert.Equal("<script>alert(1)</script>&amp;", _screen.Spans(0)[0].Text);
    }

    private TerminalScreen Filled()
    {
        _screen.Feed(string.Concat(Enumerable.Range(0, 30).Select(line => $"line {line}\r\n")) + "\u001b[5;7H\u001b[32m");
        return _screen;
    }
}
