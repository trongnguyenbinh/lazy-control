using System.Text;

namespace LazyControl.Core;

public readonly record struct TerminalSpan(string Text, TerminalStyle Style, int Cells)
{
    public override string ToString() => $"{Cells}";
}

public sealed record TerminalLine(IReadOnlyList<TerminalSpan> Spans)
{
    public static TerminalLine Empty { get; } = new([]);

    public override string ToString() => $"{Spans.Count}";
}

public readonly record struct TerminalPlace(long Line, int Column);

public readonly record struct TerminalRowChange(int Row, TerminalLine Line);

public sealed record TerminalChanges(IReadOnlyList<TerminalRowChange> Rows, int CursorColumn, int CursorRow, bool IsCursorVisible, bool IsFullScreen,
    long FirstLine, long FirstScreenLine)
{
    public override string ToString() => $"{Rows.Count}";
}

public sealed class TerminalScreen
{
    private const string LineEnd = "\r\n";
    private readonly TerminalAnswers _answers;
    private readonly TerminalInterpreter _interpreter;
    private readonly TerminalParser _parser;
    private (TerminalRow? Row, int Version)[] _shown;

    public TerminalScreen(int columns, int rows, TimeProvider clock)
    {
        Check(columns, rows);
        (Columns, Rows) = (columns, rows);
        _answers = new(clock);
        _interpreter = new(columns, rows, _answers);
        _parser = new(_interpreter);
        _shown = new (TerminalRow?, int)[rows];
    }

    public int Columns { get; private set; }
    public int Rows { get; private set; }
    public int CursorColumn => _interpreter.Page.Column;
    public int CursorRow => _interpreter.Page.Row;
    public bool IsCursorVisible => _interpreter.IsCursorVisible;
    public bool IsFullScreen => _interpreter.IsFullScreen;
    public bool UsesApplicationKeys => _interpreter.UsesApplicationKeys;
    public long FirstLine => _interpreter.Scrollback.Dropped;
    public long FirstScreenLine => FirstLine + _interpreter.Scrollback.Count;

    private long LastLine => FirstScreenLine + Rows - 1;

    public byte[] Read(ReadOnlySpan<byte> output)
    {
        _parser.Read(output);
        return _answers.Take();
    }

    public void Resize(int columns, int rows)
    {
        Check(columns, rows);
        if ((columns, rows) == (Columns, Rows)) return;
        (Columns, Rows) = (columns, rows);
        _interpreter.Resize(columns, rows);
        ShowAll();
    }

    public void ShowAll() => _shown = new (TerminalRow?, int)[Rows];

    public TerminalChanges TakeChanges()
    {
        var changed = new List<TerminalRowChange>();
        var rows = _interpreter.Page.Rows;
        for (var row = 0; row < Rows; row++)
        {
            if (_shown[row] == (rows[row], rows[row].Version)) continue;
            _shown[row] = (rows[row], rows[row].Version);
            changed.Add(new(row, rows[row].ToLine()));
        }
        return new(changed, CursorColumn, CursorRow, IsCursorVisible, IsFullScreen, FirstLine, FirstScreenLine);
    }

    public TerminalLine LineAt(long line) => RowAt(line)?.ToLine() ?? TerminalLine.Empty;

    public string AllText() => CopyText(new(FirstLine, 0), new(LastLine, Columns)).TrimEnd();

    public string CopyText(TerminalPlace from, TerminalPlace to)
    {
        if (from.Line < FirstLine) from = new(FirstLine, 0);
        if (to.Line > LastLine) to = new(LastLine, int.MaxValue);
        var text = new StringBuilder();
        for (var line = from.Line; line <= to.Line; line++)
        {
            var row = RowAt(line)!;
            var part = row.TextBetween(line == from.Line ? from.Column : 0, line == to.Line ? to.Column : int.MaxValue);
            var goesOn = row.GoesOn && line < to.Line;
            text.Append(goesOn ? part : part.TrimEnd(' '));
            if (!goesOn && line < to.Line) text.Append(LineEnd);
        }
        return text.ToString();
    }

    private static void Check(int columns, int rows)
    {
        if (!TerminalSize.IsValid(columns, rows)) throw new ArgumentOutOfRangeException(nameof(columns), "The size of a terminal is outside its range.");
    }

    private TerminalRow? RowAt(long line)
    {
        if (line < FirstLine || line > LastLine) return null;
        return line < FirstScreenLine ? _interpreter.Scrollback[(int)(line - FirstLine)] : _interpreter.Page.Rows[(int)(line - FirstScreenLine)];
    }
}
