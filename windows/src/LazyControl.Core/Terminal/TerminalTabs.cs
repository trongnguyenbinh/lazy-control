namespace LazyControl.Core;

internal sealed class TerminalTabs
{
    private const int Distance = 8;
    private readonly bool[] _stops = new bool[TerminalSize.MaxColumns];

    public TerminalTabs() => Reset();

    public void Reset()
    {
        for (var column = 0; column < _stops.Length; column++) _stops[column] = column % Distance == 0;
    }

    public void Set(int column) => _stops[column] = true;

    public void Remove(int column) => _stops[column] = false;

    public void RemoveAll() => Array.Clear(_stops);

    public int After(int column, int count, int last)
    {
        while (count-- > 0 && column < last)
        {
            do column++;
            while (column < last && !_stops[column]);
        }
        return column;
    }

    public int Before(int column, int count)
    {
        while (count-- > 0 && column > 0)
        {
            do column--;
            while (column > 0 && !_stops[column]);
        }
        return column;
    }
}
