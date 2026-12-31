using System.Buffers.Binary;

namespace LazyControl.Core;

public static class RingTone
{
    private const int SampleRate = 44_100;
    private const int SampleSize = 2;
    private const int HeaderSize = 44;
    private const int FormatSize = 16;
    private const short Pcm = 1;
    private const short Channels = 1;
    private const double Loudness = 20_000;
    private const double BeepSeconds = 0.25;
    private const double FadeSeconds = 0.01;
    private static readonly (double Start, double Frequency)[] Beeps = [(0, 880), (0.3, 1100)];

    public static byte[] Create()
    {
        const int size = SampleRate * SampleSize;
        var wave = GC.AllocateArray<byte>(HeaderSize + size, pinned: true);
        "RIFF"u8.CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), wave.Length - 8);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(16), FormatSize);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(20), Pcm);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(22), Channels);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(24), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(28), size);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(32), SampleSize);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(34), SampleSize * 8);
        "data"u8.CopyTo(wave.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(40), size);
        for (var sample = 0; sample < SampleRate; sample++)
            BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(HeaderSize + sample * SampleSize), (short)LevelAt(sample / (double)SampleRate));
        return wave;
    }

    private static double LevelAt(double second)
    {
        foreach (var (start, frequency) in Beeps)
        {
            var time = second - start;
            if (time is < 0 or >= BeepSeconds) continue;
            var fade = Math.Min(1, Math.Min(time, BeepSeconds - time) / FadeSeconds);
            return Loudness * fade * Math.Sin(2 * Math.PI * frequency * time);
        }
        return 0;
    }
}
