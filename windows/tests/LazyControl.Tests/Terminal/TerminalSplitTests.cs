using System.Text;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalSplitTests
{
    private const string Sample = "Tiếng Vie\u0323\u0302t 中文😀\u001b[1;31mred\u001b[0m\r\n\u001b]0;title\u001b\\after\u001b]2;ệ\ax\u001b[2;3H\u001b[6n"
        + "\u001b(0qx\u001b(B\u001b[?1049h\u001b[2J\u001b[c full \u001b[?1049l"
        + "\u001b[38;2;1;200;3mgreen\u001b[12\u0018no\u001bP1;2q~~\u001b\\\u001b[3@\u001b[!pend";

    private static readonly string[] Pieces =
    [
        "\u001b", "\u001b[", "\u001b]", "\u001bP", "\u001b_", "\u001b\\", "\a", "\r", "\n", "\b", "\t",
        "\u0018", ";", "?", ":", "!", " ", "0", "1", "7", "25", "38;5;",
        "48;2;1;2;3", "99999", "32767", "1049h", "1049l", "1h", "a", "word", "ệ", "e\u0323\u0302", "\u0301", "中", "😀", "\u202e", "\u200d", "\u009b", "\ufe0f"
    ];

    [Fact]
    public void The_result_is_the_same_wherever_the_bytes_are_cut()
    {
        var bytes = Encoding.UTF8.GetBytes(Sample);
        var expected = Read(bytes, []);

        Assert.Contains("green", expected);
        for (var cut = 1; cut < bytes.Length; cut++) Assert.Equal(expected, Read(bytes, [cut]));
        Assert.Equal(expected, Read(bytes, Enumerable.Range(1, bytes.Length - 1)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Random_sequences_do_no_harm(int seed) => Check(new(seed), random =>
    {
        var output = new List<byte>();
        while (output.Count < 40_000)
        {
            if (random.Next(8) == 0) output.Add((byte)random.Next(256));
            else if (random.Next(4) == 0)
                output.AddRange(Encoding.ASCII.GetBytes($"\u001b[{random.Next(60)};{random.Next(60)}{(char)random.Next('@', '\u007f')}"));
            else output.AddRange(Encoding.UTF8.GetBytes(Pieces[random.Next(Pieces.Length)]));
        }
        return [.. output];
    });

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void Random_bytes_do_no_harm(int seed) => Check(new(seed), random =>
    {
        var output = new byte[60_000];
        random.NextBytes(output);
        return output;
    });

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void Sizes_change_between_random_sequences(int seed)
    {
        var random = new Random(seed);
        var screen = new TerminalScreen(20, 5, new ManualClock());
        for (var round = 0; round < 3000; round++)
        {
            screen.Feed(string.Concat(Enumerable.Range(0, 20).Select(_ => Pieces[random.Next(Pieces.Length)])));
            if (round % 5 == 0) screen.Resize(random.Next(20, 90), random.Next(5, 40));
            if (round % 7 == 0) CheckRows(screen, screen.TakeChanges());
        }
        AssertInside(screen);
    }

    private static void Check(Random random, Func<Random, byte[]> create)
    {
        var bytes = create(random);
        var cuts = new SortedSet<int>(Enumerable.Range(0, 3000).Select(_ => random.Next(1, bytes.Length)));

        Assert.Equal(Read(bytes, []), Read(bytes, cuts));
    }

    private static string Read(byte[] bytes, IEnumerable<int> cuts)
    {
        var screen = new TerminalScreen(40, 10, new ManualClock());
        var answers = new List<byte>();
        var from = 0;
        foreach (var cut in cuts.Append(bytes.Length))
        {
            answers.AddRange(screen.Read(bytes.AsSpan(from, cut - from)));
            from = cut;
        }
        AssertInside(screen);
        CheckRows(screen, screen.TakeChanges());
        Assert.InRange(answers.Count, 0, 80);
        return screen.State() + Encoding.ASCII.GetString([.. answers]);
    }

    private static void AssertInside(TerminalScreen screen)
    {
        Assert.InRange(screen.CursorColumn, 0, screen.Columns - 1);
        Assert.InRange(screen.CursorRow, 0, screen.Rows - 1);
        Assert.InRange(screen.FirstScreenLine - screen.FirstLine, 0, 5000);
        Assert.DoesNotContain(screen.AllText(), letter => char.IsControl(letter) && letter is not ('\r' or '\n') || letter is '\u202e' or '\u200d');
    }

    private static void CheckRows(TerminalScreen screen, TerminalChanges changes)
    {
        foreach (var (row, line) in changes.Rows)
        {
            Assert.InRange(row, 0, screen.Rows - 1);
            Assert.InRange(line.Spans.Sum(span => span.Cells), 0, screen.Columns);
        }
    }
}
