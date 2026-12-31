using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LazyControl.Core;
using Windows.Storage.Streams;

namespace LazyControl;

public static class SmallPng
{
    private const ulong MaxSource = 16 * 1024 * 1024;

    public static async Task<byte[]?> ReadAsync(IRandomAccessStreamReference? source)
    {
        if (source is null) return null;
        try
        {
            using var stream = await source.OpenReadAsync();
            if (stream.Size is 0 or > MaxSource) return null;
            using var reader = new DataReader(stream);
            await reader.LoadAsync((uint)stream.Size);
            var content = new byte[stream.Size];
            reader.ReadBytes(content);
            return Of(content);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static byte[]? Of(byte[] picture)
    {
        try
        {
            BitmapSource source = BitmapFrame.Create(new MemoryStream(picture), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            var scale = (double)SmallPicture.MaxSide / Math.Max(source.PixelWidth, source.PixelHeight);
            if (scale < 1) source = new TransformedBitmap(source, new ScaleTransform(ScaleOf(source.PixelWidth, scale), ScaleOf(source.PixelHeight, scale)));
            return Encode(source) is { } png && SmallPicture.NameOf(png) is not null ? png
                : Encode(new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0)) is { } opaque && SmallPicture.NameOf(opaque) is not null ? opaque : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static double ScaleOf(int side, double scale) => Math.Max(1, Math.Floor(side * scale)) / side;

    private static byte[] Encode(BitmapSource source)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
