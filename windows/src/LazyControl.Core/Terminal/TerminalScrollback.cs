namespace LazyControl.Core;

internal sealed class TerminalScrollback
{
    private const int MaxRows = 5000;
    private const long MaxBytes = 8_388_608;
    private readonly (TerminalRow? Row, int Bytes)[] _rows = new (TerminalRow?, int)[MaxRows];
    private int _oldest;
    private long _bytes;

    public int Count { get; private set; }

    public long Dropped { get; private set; }

    public TerminalRow this[int index] => _rows[(_oldest + index) % MaxRows].Row!;

    public void Add(TerminalRow row)
    {
        var bytes = row.Pack();
        while (Count == MaxRows || Count > 0 && _bytes + bytes > MaxBytes) DropOldest();
        _rows[(_oldest + Count) % MaxRows] = (row, bytes);
        _bytes += bytes;
        Count++;
    }

    private void DropOldest()
    {
        _bytes -= _rows[_oldest].Bytes;
        _rows[_oldest] = default;
        _oldest = (_oldest + 1) % MaxRows;
        Count--;
        Dropped++;
    }
}
