using System.IO;
using System.Windows.Media.Imaging;

namespace LazyControl;

public static class PicturePreview
{
    private const int MaxSide = 320;

    public static byte[]? Of(byte[] png)
    {
        try
        {
            var size = BitmapDecoder.Create(new MemoryStream(png), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.StreamSource = new MemoryStream(png);
            if (size.PixelWidth > MaxSide && size.PixelWidth >= size.PixelHeight) picture.DecodePixelWidth = MaxSide;
            else if (size.PixelHeight > MaxSide) picture.DecodePixelHeight = MaxSide;
            picture.EndInit();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var preview = new MemoryStream();
            encoder.Save(preview);
            return preview.ToArray();
        }
        catch (Exception)
        {
            return null;
        }
    }
}
