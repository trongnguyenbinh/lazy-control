using System.Text;

namespace LazyControl.Core;

internal sealed class TerminalPage
{
    private readonly TerminalScrollback? _scrollback;
    private TerminalRow[] _rows;
    private int _columns;
    private int _top;
    private int _bottom;
    private bool _isRowFull;
    private Saved _saved;

    public TerminalPage(int columns, int rows, TerminalScrollback? scrollback)
    {
        _columns = columns;
        _scrollback = scrollback;
        _rows = [.. Enumerable.Range(0, rows).Select(_ => new TerminalRow(columns, default))];
        _bottom = rows - 1;
    }

    public int Column { get; private set; }
    public int Row { get; private set; }
    public TerminalStyle Style { get; set; }
    public bool DrawsLines { get; set; }
    public IReadOnlyList<TerminalRow> Rows => _rows;

    private int LastRow => _rows.Length - 1;
    private TerminalRow Current => _rows[Row];

    public void Write(ReadOnlySpan<byte> letters)
    {
        while (letters.Length > 0)
        {
            WrapIfFull();
            var count = Math.Min(letters.Length, _columns - Column);
            Current.Write(Column, letters[..count], Style);
            Advance(count);
            letters = letters[count..];
        }
    }

    public void Write(Rune letter, int cells)
    {
        WrapIfFull();
        if (Column + cells > _columns)
        {
            Current.Erase(Column, _columns, default);
            Wrap();
        }
        Current.Write(Column, letter, cells, Style);
        Advance(cells);
    }

    public void AddMark(Rune mark)
    {
        var column = _isRowFull ? Column : Column - 1;
        if (column >= 0) Current.AddMark(column, mark);
    }

    public void MoveTo(int column, int row)
    {
        Column = Math.Clamp(column, 0, _columns - 1);
        Row = Math.Clamp(row, 0, LastRow);
        _isRowFull = false;
    }

    public void MoveUp(int count) => MoveTo(Column, Math.Max(Row - count, Row >= _top ? _top : 0));

    public void MoveDown(int count) => MoveTo(Column, Math.Min(Row + count, Row <= _bottom ? _bottom : LastRow));

    public void NextRow()
    {
        _isRowFull = false;
        if (Row == _bottom) ScrollUp(1);
        else if (Row < LastRow) Row++;
    }

    public void PreviousRow()
    {
        _isRowFull = false;
        if (Row == _top) ScrollDown(1);
        else if (Row > 0) Row--;
    }

    public void ScrollUp(int count)
    {
        count = Math.Min(count, _bottom - _top + 1);
        if (_scrollback is not null && _top == 0)
            for (var row = 0; row < count; row++) _scrollback.Add(_rows[row]);
        RemoveRows(_top, count);
    }

    public void ScrollDown(int count) => InsertRows(_top, count);

    public void InsertRows(int count)
    {
        if (!IsInMargins) return;
        InsertRows(Row, count);
        MoveTo(0, Row);
    }

    public void DeleteRows(int count)
    {
        if (!IsInMargins) return;
        RemoveRows(Row, Math.Min(count, _bottom - Row + 1));
        MoveTo(0, Row);
    }

    public void SetMargins(int top, int bottom)
    {
        bottom = Math.Min(bottom, LastRow);
        if (top >= bottom) return;
        (_top, _bottom) = (top, bottom);
        MoveTo(0, 0);
    }

    public void ResetMargins() => (_top, _bottom) = (0, LastRow);

    public void InsertCells(int count) => Edit(row => row.Insert(Column, count, Style.Blank));

    public void DeleteCells(int count) => Edit(row => row.Delete(Column, count, Style.Blank));

    public void EraseCells(int count) => EraseInRow(Column, Math.Min(Column + count, _columns));

    public void EraseRowEnd() => EraseInRow(Column, _columns);

    public void EraseRowStart() => EraseInRow(0, Column + 1);

    public void EraseRow() => EraseInRow(0, _columns);

    public void EraseBelow()
    {
        EraseRowEnd();
        EraseRows(Row + 1, _rows.Length);
    }

    public void EraseAbove()
    {
        EraseRowStart();
        EraseRows(0, Row);
    }

    public void EraseAll()
    {
        _isRowFull = false;
        EraseRows(0, _rows.Length);
    }

    public void Save() => _saved = new(Column, Row, Style, DrawsLines, _isRowFull);

    public void ForgetSaved() => _saved = default;

    public void Restore()
    {
        MoveTo(_saved.Column, _saved.Row);
        (Style, DrawsLines) = (_saved.Style, _saved.DrawsLines);
        _isRowFull = _saved.IsRowFull && Column == _columns - 1;
    }

    public void Resize(int columns, int rows)
    {
        foreach (var row in _rows) row.Resize(columns);
        _columns = columns;
        var kept = _rows.ToList();
        while (kept.Count > rows && kept.Count - 1 > Row && kept[^1].IsEmpty) kept.RemoveAt(kept.Count - 1);
        var pushed = Math.Min(Math.Max(0, kept.Count - rows), Row);
        foreach (var row in kept.Take(pushed)) _scrollback?.Add(row);
        kept = kept.Skip(pushed).Take(rows).ToList();
        while (kept.Count < rows) kept.Add(new(columns, default));
        _rows = [.. kept];
        ResetMargins();
        MoveTo(Column, Row - pushed);
        _saved = _saved with { Row = Math.Max(0, _saved.Row - pushed) };
    }

    private bool IsInMargins => Row >= _top && Row <= _bottom;

    private void Advance(int cells)
    {
        Column += cells;
        if (Column < _columns) return;
        Column = _columns - 1;
        _isRowFull = true;
    }

    private void WrapIfFull()
    {
        if (_isRowFull) Wrap();
    }

    private void Wrap()
    {
        Current.GoOn();
        Column = 0;
        NextRow();
    }

    private void Edit(Action<TerminalRow> change)
    {
        _isRowFull = false;
        change(Current);
    }

    private void EraseInRow(int from, int to)
    {
        _isRowFull = false;
        Current.Erase(from, to, Style.Blank);
    }

    private void EraseRows(int from, int to)
    {
        for (var row = from; row < to; row++) _rows[row].Erase(0, _columns, Style.Blank);
    }

    private void RemoveRows(int from, int count)
    {
        Array.Copy(_rows, from + count, _rows, from, _bottom + 1 - from - count);
        FillRows(_bottom + 1 - count, count);
    }

    private void InsertRows(int from, int count)
    {
        count = Math.Min(count, _bottom - from + 1);
        Array.Copy(_rows, from, _rows, from + count, _bottom + 1 - from - count);
        FillRows(from, count);
    }

    private void FillRows(int from, int count)
    {
        for (var row = from; row < from + count; row++) _rows[row] = new(_columns, Style.Blank);
    }

    private readonly record struct Saved(int Column, int Row, TerminalStyle Style, bool DrawsLines, bool IsRowFull);
}
