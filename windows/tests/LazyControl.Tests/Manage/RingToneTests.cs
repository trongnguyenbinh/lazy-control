using System.Buffers.Binary;
using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Manage;

public sealed class RingToneTests
{
    [Fact]
    public void IsAWaveThatCanBeRepeated()
    {
        var wave = RingTone.Create();
        Assert.Equal("RIFF", Encoding.ASCII.GetString(wave, 0, 4));
        Assert.Equal(wave.Length - 8, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(4)));
        Assert.Equal("WAVEfmt ", Encoding.ASCII.GetString(wave, 8, 8));
        Assert.Equal(16, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(16)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(20)));
        Assert.Equal(1, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)));
        Assert.Equal(44100, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)));
        Assert.Equal(88200, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(28)));
        Assert.Equal(2, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(32)));
        Assert.Equal(16, BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(34)));
        Assert.Equal("data", Encoding.ASCII.GetString(wave, 36, 4));
        Assert.Equal(88200, BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)));
        Assert.Equal(88244, wave.Length);

        var samples = Enumerable.Range(0, 44100).Select(at => (int)BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(44 + at * 2))).ToList();
        Assert.Equal((0, 0), (samples[0], samples[^1]));
        Assert.InRange(samples.Max(), 15000, 32767);
        Assert.InRange(samples.Zip(samples.Skip(1), (one, next) => Math.Abs(next - one)).Max(), 1, 4000);
    }
}
