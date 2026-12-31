using System.Text;

namespace LazyControl.Core;

public sealed class QrCode
{
    private const int SmallestSize = 21;
    private const int SizeStep = 4;
    private const int FinderSize = 7;
    private const int FormatLine = 8;
    private const int TimingLine = 6;
    private const int ByteMode = 0b0100;
    private const int HeaderNibbles = 3;
    private const int FormatGenerator = 0x537;
    private const int FormatMask = 0x5412;
    private const int FormatCorrectionBits = 10;
    private const int FormatBits = 15;
    private const byte FirstFiller = 0xec;
    private const byte SecondFiller = 0x11;
    private static readonly Version[] Versions = [new(1, 16, 10), new(1, 28, 16), new(1, 44, 26), new(2, 32, 18), new(2, 43, 24), new(4, 27, 16)];
    private readonly int _size;
    private readonly bool[,] _dark;
    private readonly bool[,] _isFixed;

    private QrCode(int size)
    {
        _size = size;
        _dark = new bool[size, size];
        _isFixed = new bool[size, size];
    }

    public IReadOnlyList<string> Rows => Enumerable.Range(0, _size)
        .Select(row => string.Concat(Enumerable.Range(0, _size).Select(column => _dark[row, column] ? '1' : '0'))).ToList();

    public static QrCode Encode(string text)
    {
        if (text.Length == 0 || !Ascii.IsValid(text)) throw new ArgumentException("The text has to be ASCII and not empty.", nameof(text));
        var number = Array.FindIndex(Versions, version => text.Length <= version.Capacity);
        if (number < 0) throw new ArgumentException("The text is too long for the code.", nameof(text));
        var code = new QrCode(SmallestSize + number * SizeStep);
        code.DrawPatterns();
        code.DrawData(Codewords(Encoding.ASCII.GetBytes(text), Versions[number]));
        code.ChooseMask();
        return code;
    }

    private static byte[] Codewords(byte[] content, Version version)
    {
        var data = new byte[version.Blocks * version.DataLength];
        data[0] = (byte)(ByteMode << 4 | content.Length >> 4);
        data[1] = (byte)(content.Length << 4);
        for (var index = 0; index < content.Length; index++)
        {
            data[index + 1] |= (byte)(content[index] >> 4);
            data[index + 2] = (byte)(content[index] << 4);
        }
        for (var index = content.Length + 2; index < data.Length; index++)
            data[index] = (index - content.Length) % 2 == 0 ? FirstFiller : SecondFiller;
        var blocks = data.Chunk(version.DataLength).ToList();
        var corrections = blocks.Select(block => QrCorrection.Of(block, version.CorrectionLength)).ToList();
        return [.. Interleave(blocks), .. Interleave(corrections)];
    }

    private static IEnumerable<byte> Interleave(List<byte[]> blocks) =>
        Enumerable.Range(0, blocks[0].Length).SelectMany(index => blocks.Select(block => block[index]));

    private void DrawPatterns()
    {
        for (var at = 0; at < _size; at++)
        {
            Fix(TimingLine, at, at % 2 == 0);
            Fix(at, TimingLine, at % 2 == 0);
        }
        var far = _size - FinderSize;
        DrawSquare(FinderSize / 2, FinderSize / 2, FinderSize / 2 + 1);
        DrawSquare(FinderSize / 2, far + FinderSize / 2, FinderSize / 2 + 1);
        DrawSquare(far + FinderSize / 2, FinderSize / 2, FinderSize / 2 + 1);
        if (_size > SmallestSize) DrawSquare(far, far, 2);
        DrawFormat(0);
    }

    private void DrawSquare(int centerRow, int centerColumn, int radius)
    {
        for (var row = Math.Max(0, centerRow - radius); row <= Math.Min(_size - 1, centerRow + radius); row++)
            for (var column = Math.Max(0, centerColumn - radius); column <= Math.Min(_size - 1, centerColumn + radius); column++)
            {
                var ring = Math.Max(Math.Abs(row - centerRow), Math.Abs(column - centerColumn));
                Fix(row, column, radius == 2 ? ring != 1 : ring is not (2 or 4));
            }
    }

    private void DrawFormat(int mask)
    {
        var rest = mask << FormatCorrectionBits;
        for (var bit = FormatBits - 1; bit >= FormatCorrectionBits; bit--)
            if ((rest >> bit & 1) == 1) rest ^= FormatGenerator << bit - FormatCorrectionBits;
        var format = (mask << FormatCorrectionBits | rest) ^ FormatMask;
        for (var bit = 0; bit < FormatBits; bit++)
        {
            var isDark = (format >> bit & 1) == 1;
            if (bit < FormatLine) Fix(bit < TimingLine ? bit : bit + 1, FormatLine, isDark);
            else Fix(FormatLine, bit == FormatLine ? FinderSize : FormatBits - 1 - bit, isDark);
            if (bit < FormatLine) Fix(FormatLine, _size - 1 - bit, isDark);
            else Fix(_size - FormatBits + bit, FormatLine, isDark);
        }
        Fix(_size - FormatLine, FormatLine, true);
    }

    private void Fix(int row, int column, bool isDark)
    {
        _dark[row, column] = isDark;
        _isFixed[row, column] = true;
    }

    private void DrawData(byte[] codewords)
    {
        var bit = 0;
        var isUpward = true;
        for (var right = _size - 1; right > 0; right -= 2)
        {
            if (right == TimingLine) right--;
            for (var step = 0; step < _size; step++)
            {
                var row = isUpward ? _size - 1 - step : step;
                for (var column = right; column >= right - 1; column--)
                {
                    if (_isFixed[row, column]) continue;
                    _dark[row, column] = bit < codewords.Length * 8 && (codewords[bit / 8] >> 7 - bit % 8 & 1) == 1;
                    bit++;
                }
            }
            isUpward = !isUpward;
        }
    }

    private void ChooseMask()
    {
        var best = Enumerable.Range(0, QrMask.Count).MinBy(mask =>
        {
            Apply(mask);
            var penalty = QrMask.PenaltyOf(_dark);
            Apply(mask);
            return penalty;
        });
        Apply(best);
    }

    private void Apply(int mask)
    {
        DrawFormat(mask);
        for (var row = 0; row < _size; row++)
            for (var column = 0; column < _size; column++)
                if (!_isFixed[row, column]) _dark[row, column] ^= QrMask.Inverts(mask, row, column);
    }

    private sealed record Version(int Blocks, int DataLength, int CorrectionLength)
    {
        public int Capacity => (Blocks * DataLength * 2 - HeaderNibbles) / 2;
    }
}
