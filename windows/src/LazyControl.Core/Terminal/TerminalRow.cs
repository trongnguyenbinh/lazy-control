using System.Text;

namespace LazyControl.Core;

internal enum CellPart : byte { Whole, Start, Rest }

internal struct TerminalCell
{
    public string? Marks;
    public int Letter;
    public TerminalStyle Style;
    public CellPart Part;
}

internal sealed class TerminalRow(int columns, TerminalStyle blank)
{
    private const int MaxMarks = 8;
    private const int FirstCapacity = 16;
    private const int RowBytes = 64;
    private const int CellBytes = 16;
    private const int MarksBytes = 48;
    private TerminalCell[] _cells = [];
    private int _length;
    private TerminalStyle _blank = blank;

    public bool GoesOn { get; private set; }

    public int Version { get; private set; }

    public bool IsEmpty => _length == 0 && _blank == default;

    public void GoOn() => GoesOn = true;

    public void Write(int column, ReadOnlySpan<byte> letters, TerminalStyle style)
    {
        var end = Open(column, letters.Length);
        for (var index = 0; index < letters.Length; index++) _cells[column + index] = new() { Letter = letters[index], Style = style };
        _length = Math.Max(_length, end);
    }

    public void Write(int column, Rune letter, int cells, TerminalStyle style)
    {
        var end = Open(column, cells);
        _cells[column] = new() { Letter = letter.Value, Style = style, Part = cells == 1 ? CellPart.Whole : CellPart.Start };
        if (cells > 1) _cells[column + 1] = new() { Style = style, Part = CellPart.Rest };
        _length = Math.Max(_length, end);
    }

    public void AddMark(int column, Rune mark)
    {
        Extend(column + 1);
        if (_cells[column].Part == CellPart.Rest) column--;
        ref var cell = ref _cells[column];
        if (cell.Marks is { } marks && marks.EnumerateRunes().Count() >= MaxMarks) return;
        cell.Marks += mark;
        Version++;
    }

    public void Erase(int from, int to, TerminalStyle style)
    {
        Version++;
        Separate(from);
        Separate(to);
        if (to >= columns)
        {
            if (_blank != style) Extend(from);
            Shorten(from);
            _blank = style;
            GoesOn = false;
        }
        else if (from < _length || _blank != style)
        {
            Extend(to);
            Clear(from, to, style);
        }
    }

    public void Insert(int column, int count, TerminalStyle style)
    {
        Version++;
        count = Math.Min(count, columns - column);
        Separate(column);
        Separate(columns - count);
        Extend(column);
        var kept = Math.Min(_length, columns - count) - column;
        Extend(column + kept + count);
        _length = column + kept + count;
        _cells.AsSpan(column, kept).CopyTo(_cells.AsSpan(column + count));
        Clear(column, column + count, style);
        GoesOn = false;
    }

    public void Delete(int column, int count, TerminalStyle style)
    {
        Version++;
        count = Math.Min(count, columns - column);
        Separate(column);
        Separate(column + count);
        if (_blank != style) Extend(columns);
        if (column < _length)
        {
            var kept = Math.Max(0, _length - column - count);
            _cells.AsSpan(_length - kept, kept).CopyTo(_cells.AsSpan(column));
            Shorten(column + kept);
        }
        _blank = style;
        GoesOn = false;
    }

    public void Resize(int newColumns)
    {
        if (newColumns < columns)
        {
            Separate(newColumns);
            if (_length > newColumns) GoesOn = false;
            Shorten(newColumns);
        }
        columns = newColumns;
        Version++;
    }

    public int Pack()
    {
        Array.Resize(ref _cells, _length);
        var marked = 0;
        foreach (var cell in _cells) marked += cell.Marks is null ? 0 : 1;
        return RowBytes + _length * CellBytes + marked * MarksBytes;
    }

    public string TextBetween(int from, int to)
    {
        var text = new StringBuilder();
        for (var column = Math.Max(0, from); column < Math.Min(to, _length); column++) Append(text, _cells[column]);
        return text.ToString();
    }

    public TerminalLine ToLine()
    {
        var spans = new List<TerminalSpan>();
        var text = new StringBuilder();
        for (var column = 0; column < _length;)
        {
            var (first, start) = (_cells[column], column);
            for (; column < _length && _cells[column].Style == first.Style && IsWide(_cells[column]) == IsWide(first); column++)
            {
                if (first.Part == CellPart.Start && column > start && _cells[column].Part == CellPart.Start) break;
                Append(text, _cells[column]);
            }
            spans.Add(new($"{text}", first.Style, column - start));
            text.Clear();
        }
        if (_blank != default && _length < columns) spans.Add(new(new(' ', columns - _length), _blank, columns - _length));
        return new(spans);
    }

    private static bool IsWide(TerminalCell cell) => cell.Part != CellPart.Whole;

    private static void Append(StringBuilder text, TerminalCell cell)
    {
        if (cell.Part == CellPart.Rest) return;
        text.Append(cell.Letter == 0 ? new Rune(' ') : new Rune(cell.Letter)).Append(cell.Marks);
    }

    private int Open(int column, int count)
    {
        var end = column + count;
        Version++;
        Separate(column);
        Separate(end);
        Extend(column);
        Reserve(end);
        if (end >= columns) GoesOn = false;
        return end;
    }

    private void Separate(int column)
    {
        if (column <= 0 || column >= _length || _cells[column].Part != CellPart.Rest) return;
        Clear(column - 1, column + 1, _cells[column].Style.Blank);
    }

    private void Extend(int length)
    {
        if (length <= _length) return;
        Reserve(length);
        Clear(_length, length, _blank);
        _length = length;
    }

    private void Reserve(int length)
    {
        if (length > _cells.Length) Array.Resize(ref _cells, Math.Clamp(_cells.Length * 2, Math.Max(length, FirstCapacity), Math.Max(length, columns)));
    }

    private void Shorten(int length)
    {
        if (length >= _length) return;
        Array.Clear(_cells, length, _length - length);
        _length = length;
    }

    private void Clear(int from, int to, TerminalStyle style) => _cells.AsSpan(from, to - from).Fill(new() { Style = style });
}
