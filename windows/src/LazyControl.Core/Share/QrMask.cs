namespace LazyControl.Core;

public static class QrMask
{
    public const int Count = 8;
    private const int LongRun = 5;
    private const int LongRunPenalty = 3;
    private const int SquarePenalty = 3;
    private const int FinderPenalty = 40;
    private const int BalancePenalty = 10;
    private const int BalanceStep = 5;
    private static readonly bool[] FinderThenLight = [true, false, true, true, true, false, true, false, false, false, false];
    private static readonly bool[] LightThenFinder = [.. FinderThenLight.Reverse()];

    public static bool Inverts(int mask, int row, int column) => mask switch
    {
        0 => (row + column) % 2 == 0,
        1 => row % 2 == 0,
        2 => column % 3 == 0,
        3 => (row + column) % 3 == 0,
        4 => (row / 2 + column / 3) % 2 == 0,
        5 => row * column % 2 + row * column % 3 == 0,
        6 => (row * column % 2 + row * column % 3) % 2 == 0,
        7 => ((row + column) % 2 + row * column % 3) % 2 == 0,
        _ => throw new ArgumentOutOfRangeException(nameof(mask))
    };

    public static int PenaltyOf(bool[,] dark)
    {
        var size = dark.GetLength(0);
        var penalty = Squares(dark, size) * SquarePenalty + Balance(dark, size);
        for (var line = 0; line < size; line++)
        {
            var row = Enumerable.Range(0, size).Select(at => dark[line, at]).ToArray();
            var column = Enumerable.Range(0, size).Select(at => dark[at, line]).ToArray();
            penalty += Runs(row) + Runs(column) + (Finders(row) + Finders(column)) * FinderPenalty;
        }
        return penalty;
    }

    private static int Runs(bool[] line)
    {
        var penalty = 0;
        for (var start = 0; start < line.Length;)
        {
            var end = start;
            while (end < line.Length && line[end] == line[start]) end++;
            if (end - start >= LongRun) penalty += LongRunPenalty + end - start - LongRun;
            start = end;
        }
        return penalty;
    }

    private static int Finders(bool[] line)
    {
        var count = 0;
        for (var start = 0; start + FinderThenLight.Length <= line.Length; start++)
        {
            var part = line.AsSpan(start, FinderThenLight.Length);
            if (part.SequenceEqual(FinderThenLight) || part.SequenceEqual(LightThenFinder)) count++;
        }
        return count;
    }

    private static int Squares(bool[,] dark, int size)
    {
        var count = 0;
        for (var row = 1; row < size; row++)
            for (var column = 1; column < size; column++)
                if (dark[row, column] == dark[row - 1, column] && dark[row, column] == dark[row, column - 1]
                    && dark[row, column] == dark[row - 1, column - 1]) count++;
        return count;
    }

    private static int Balance(bool[,] dark, int size)
    {
        var count = dark.Cast<bool>().Count(isDark => isDark);
        return Math.Abs(count * 100 - size * size * 50) / (size * size * BalanceStep) * BalancePenalty;
    }
}
