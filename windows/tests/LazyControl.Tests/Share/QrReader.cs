using System.Text;

namespace LazyControl.Tests.Share;

internal static class QrReader
{
    private static readonly string[] LevelMFormats =
    [
        "101010000010010", "101000100100101", "101111001111100", "101101101001011",
        "100010111111001", "100000011001110", "100111110010111", "100101010100000"
    ];
    private static readonly (int Blocks, int Data, int Correction)[] LevelM = [(1, 16, 10), (1, 28, 16), (1, 44, 26), (2, 32, 18), (2, 43, 24), (4, 27, 16)];

    public static int MaskOf(IReadOnlyList<string> rows)
    {
        var size = rows.Count;
        var beside = new StringBuilder();
        for (var x = 0; x <= 5; x++) beside.Append(rows[8][x]);
        beside.Append(rows[8][7]).Append(rows[8][8]).Append(rows[7][8]);
        for (var y = 5; y >= 0; y--) beside.Append(rows[y][8]);
        var split = new StringBuilder();
        for (var y = size - 1; y >= size - 7; y--) split.Append(rows[y][8]);
        for (var x = size - 8; x < size; x++) split.Append(rows[8][x]);
        Assert.Equal(beside.ToString(), split.ToString());
        return Array.IndexOf(LevelMFormats, beside.ToString());
    }

    public static bool IsMasked(int mask, int y, int x) => mask switch
    {
        0 => (y + x) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (y + x) % 3 == 0,
        4 => (y / 2 + x / 3) % 2 == 0,
        5 => y * x % 2 + y * x % 3 == 0,
        6 => (y * x % 2 + y * x % 3) % 2 == 0,
        7 => ((y + x) % 2 + y * x % 3) % 2 == 0,
        _ => throw new ArgumentOutOfRangeException(nameof(mask))
    };

    public static string FormatOf(int mask) => LevelMFormats[mask];

    public static bool IsFunction(int size, int y, int x)
    {
        if (y == 6 || x == 6) return true;
        if (y <= 8 && x <= 8 || y <= 8 && x >= size - 8 || y >= size - 8 && x <= 8) return true;
        return size > 21 && Math.Abs(y - (size - 7)) <= 2 && Math.Abs(x - (size - 7)) <= 2;
    }

    public static string Read(IReadOnlyList<string> rows)
    {
        var size = rows.Count;
        Assert.All(rows, row => Assert.Equal(size, row.Length));
        CheckPatterns(rows);
        var (blocks, dataLength, correction) = LevelM[(size - 21) / 4];
        var mask = MaskOf(rows);
        Assert.InRange(mask, 0, 7);
        var bits = new List<int>();
        var up = true;
        foreach (var right in Enumerable.Range(0, size).Reverse().Where(x => x != 6).Chunk(2))
        {
            foreach (var y in up ? Enumerable.Range(0, size).Reverse() : Enumerable.Range(0, size))
                foreach (var x in right)
                    if (!IsFunction(size, y, x)) bits.Add((rows[y][x] == '1') ^ IsMasked(mask, y, x) ? 1 : 0);
            up = !up;
        }
        var codewords = bits.Chunk(8).Where(chunk => chunk.Length == 8).Select(chunk => (byte)chunk.Aggregate(0, (value, bit) => value * 2 + bit)).ToArray();
        Assert.Equal(blocks * (dataLength + correction), codewords.Length);
        Assert.All(bits.Skip(codewords.Length * 8), bit => Assert.Equal(0, bit));
        var data = new List<byte>();
        for (var block = 0; block < blocks; block++)
        {
            var own = Enumerable.Range(0, dataLength + correction).Select(index => codewords[index * blocks + block]).ToArray();
            for (var power = 0; power < correction; power++) Assert.Equal(0, Evaluate(own, power));
            data.AddRange(own.Take(dataLength));
        }
        Assert.Equal(4, data[0] >> 4);
        var nibbles = data.SelectMany(value => new[] { value >> 4, value & 15 }).Skip(1).ToArray();
        var bytes = nibbles.Chunk(2).Where(pair => pair.Length == 2).Select(pair => (byte)(pair[0] * 16 + pair[1])).ToArray();
        return Encoding.ASCII.GetString(bytes, 1, bytes[0]);
    }

    private static void CheckPatterns(IReadOnlyList<string> rows)
    {
        var size = rows.Count;
        string[] finder = ["11111110", "10000010", "10111010", "10111010", "10111010", "10000010", "11111110", "00000000"];
        for (var y = 0; y < 8; y++)
        {
            Assert.Equal(finder[y], rows[y][..8]);
            Assert.Equal(new string(finder[y].Reverse().ToArray()), rows[y][^8..]);
            Assert.Equal(finder[7 - y], rows[size - 8 + y][..8]);
        }
        for (var at = 8; at < size - 8; at++)
        {
            Assert.Equal(at % 2 == 0 ? '1' : '0', rows[6][at]);
            Assert.Equal(at % 2 == 0 ? '1' : '0', rows[at][6]);
        }
        Assert.Equal('1', rows[size - 8][8]);
        if (size == 21) return;
        string[] alignment = ["11111", "10001", "10101", "10001", "11111"];
        for (var y = 0; y < 5; y++) Assert.Equal(alignment[y], rows[size - 9 + y][(size - 9)..(size - 4)]);
    }

    private static int Evaluate(byte[] block, int power)
    {
        var point = 1;
        for (var step = 0; step < power; step++) point = Times(point, 2);
        return block.Aggregate(0, (sum, value) => Times(sum, point) ^ value);
    }

    private static int Times(int left, int right)
    {
        var product = 0;
        for (var bit = 0; bit < 8; bit++) if ((right >> bit & 1) == 1) product ^= left << bit;
        for (var bit = 14; bit >= 8; bit--) if ((product >> bit & 1) == 1) product ^= 285 << bit - 8;
        return product;
    }
}
