namespace LazyControl.Core;

public static class QrCorrection
{
    private const int FieldPolynomial = 0x11d;
    private const int HighestBit = 7;

    public static byte[] Of(ReadOnlySpan<byte> data, int count)
    {
        var generator = Generator(count);
        var rest = new byte[count];
        foreach (var value in data)
        {
            var factor = (byte)(value ^ rest[0]);
            rest.AsSpan(1).CopyTo(rest);
            rest[^1] = 0;
            for (var index = 0; index < count; index++) rest[index] ^= Multiply(generator[index], factor);
        }
        return rest;
    }

    private static byte[] Generator(int count)
    {
        var factors = new byte[count];
        factors[^1] = 1;
        byte root = 1;
        for (var degree = 0; degree < count; degree++)
        {
            for (var index = 0; index < count; index++)
                factors[index] = (byte)(Multiply(factors[index], root) ^ (index + 1 < count ? factors[index + 1] : 0));
            root = Multiply(root, 2);
        }
        return factors;
    }

    private static byte Multiply(byte left, byte right)
    {
        var product = 0;
        for (var bit = HighestBit; bit >= 0; bit--)
        {
            product = product << 1 ^ (product >> HighestBit) * FieldPolynomial;
            product ^= (right >> bit & 1) * left;
        }
        return (byte)product;
    }
}
