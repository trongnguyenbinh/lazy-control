using LazyControl.Core;

namespace LazyControl.Tests.Share;

public sealed class QrCodeTests
{
    [Theory]
    [InlineData("10200C566180EC11EC11EC11EC11EC11", 10, "A524D4C1ED36C7872C55")]
    [InlineData("205B0B78D172DC4D4340EC11EC11EC11", 10, "C4232777EBD7E7E25D17")]
    public void CorrectionMatchesTheWorkedExamples(string data, int count, string correction) =>
        Assert.Equal(correction, Convert.ToHexString(QrCorrection.Of(Convert.FromHexString(data), count)));

    [Theory]
    [InlineData(1, 21)]
    [InlineData(14, 21)]
    [InlineData(15, 25)]
    [InlineData(26, 25)]
    [InlineData(27, 29)]
    [InlineData(42, 29)]
    [InlineData(43, 33)]
    [InlineData(62, 33)]
    [InlineData(63, 37)]
    [InlineData(84, 37)]
    [InlineData(85, 41)]
    [InlineData(106, 41)]
    public void EveryVersionIsReadBack(int length, int size)
    {
        var text = string.Concat(Enumerable.Range(0, length).Select(index => (char)('!' + index * 37 % 90)));
        var rows = QrCode.Encode(text).Rows;
        Assert.Equal(size, rows.Count);
        Assert.Equal(text, QrReader.Read(rows));
    }

    [Fact]
    public void EveryMaskIsChosenForSomeTextAndReadBack()
    {
        var masks = new HashSet<int>();
        for (var number = 0; number < 2000 && masks.Count < 8; number++)
        {
            var text = $"http://192.168.{number / 250}.{number % 250}:50000/{number * 7919}";
            var rows = QrCode.Encode(text).Rows;
            Assert.Equal(text, QrReader.Read(rows));
            masks.Add(QrReader.MaskOf(rows));
        }
        Assert.Equal(8, masks.Count);
    }

    [Theory]
    [InlineData("http://192.168.1.20:50123/abc")]
    [InlineData("a")]
    [InlineData("http://10.0.0.2:65535/AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public void TheMaskWithTheLowestPenaltyIsChosen(string text)
    {
        var rows = QrCode.Encode(text).Rows;
        var chosen = QrReader.MaskOf(rows);
        var penalties = Enumerable.Range(0, 8).Select(mask => QrMask.PenaltyOf(WithMask(rows, chosen, mask))).ToList();
        Assert.Equal(penalties.Min(), penalties[chosen]);
        Assert.True(penalties.Distinct().Count() > 1);
    }

    [Fact]
    public void PenaltiesFollowTheStandard()
    {
        Assert.Equal(42 * 19 + 400 * 3 + 100, QrMask.PenaltyOf(new bool[21, 21]));
        var board = new bool[21, 21];
        for (var y = 0; y < 21; y++)
            for (var x = 0; x < 21; x++) board[y, x] = (y + x) % 2 == 0;
        Assert.Equal(0, QrMask.PenaltyOf(board));
        bool[] finder = [true, false, true, true, true, false, true, false, false, false, false];
        for (var x = 0; x < 11; x++) board[10, x] = finder[x];
        Assert.InRange(QrMask.PenaltyOf(board), 40, 79);
    }

    [Theory]
    [InlineData("")]
    [InlineData("caf\u00e9")]
    public void OnlyShortAsciiIsTaken(string text) => Assert.Throws<ArgumentException>(() => QrCode.Encode(text));

    [Fact]
    public void ATextThatIsTooLongIsRefused() => Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('a', 107)));

    private static bool[,] WithMask(IReadOnlyList<string> rows, int from, int to)
    {
        var size = rows.Count;
        var board = new bool[size, size];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
                board[y, x] = rows[y][x] == '1' ^ (!QrReader.IsFunction(size, y, x) && QrReader.IsMasked(from, y, x) != QrReader.IsMasked(to, y, x));
        var format = QrReader.FormatOf(to);
        int[] besideX = [0, 1, 2, 3, 4, 5, 7, 8, 8, 8, 8, 8, 8, 8, 8];
        int[] besideY = [8, 8, 8, 8, 8, 8, 8, 8, 7, 5, 4, 3, 2, 1, 0];
        for (var bit = 0; bit < 15; bit++)
        {
            board[besideY[bit], besideX[bit]] = format[bit] == '1';
            if (bit < 7) board[size - 1 - bit, 8] = format[bit] == '1';
            else board[8, size - 15 + bit] = format[bit] == '1';
        }
        return board;
    }
}
