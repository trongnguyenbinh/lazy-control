using System.IO;
using System.Windows.Media.Imaging;
using LazyControl.Core;

namespace LazyControl;

public sealed class DecodedContent(ClipboardContent content)
{
    private readonly Lazy<BitmapSource?> _picture = new(() => content.Text is null ? Decode(content.Bytes) : null);

    public ClipboardContent Content => content;
    public BitmapSource? Picture => _picture.Value;
    public bool IsUsable => content.Text is not null || Picture is not null;

    private static BitmapSource? Decode(byte[] png)
    {
        try
        {
            return BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch (Exception)
        {
            return null;
        }
    }
}
