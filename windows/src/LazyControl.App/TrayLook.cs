using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using LazyControl.Core;

namespace LazyControl;

public static class TrayLook
{
    private const string AppName = "Lazy Control";
    private const string Ellipsis = "…";
    private const string ControlledKey = "pill.controlled";
    private const int MaxTooltip = 127;
    private const float DrawnSize = 16;
    private static readonly Color Mark = Color.FromArgb(0xd4, 0x2a, 0x3c);
    private static readonly Color Disc = Color.FromArgb(0x7a, 0x5c, 0xf0);

    public static string Tooltip(Texts texts, string? phone, bool hasUnseen = false)
    {
        if (phone is null) return hasUnseen ? texts["tray.unseen"] : AppName;
        var full = texts.Format(ControlledKey, phone);
        if (full.Length <= MaxTooltip) return full;
        var length = Math.Max(1, phone.Length - (full.Length - MaxTooltip) - Ellipsis.Length);
        if (char.IsHighSurrogate(phone[length - 1])) length--;
        return texts.Format(ControlledKey, phone[..length].TrimEnd() + Ellipsis);
    }

    public static Icon DrawControlled(Size size)
    {
        using var picture = Draw(size);
        return ToIcon(picture);
    }

    public static Icon DrawUnseen(Icon normal, Size size)
    {
        using var picture = new Bitmap(size.Width, size.Height);
        using (var drawing = Graphics.FromImage(picture))
        {
            drawing.SmoothingMode = SmoothingMode.AntiAlias;
            drawing.PixelOffsetMode = PixelOffsetMode.Half;
            drawing.DrawIcon(normal, new Rectangle(Point.Empty, size));
            drawing.ScaleTransform(size.Width / DrawnSize, size.Height / DrawnSize);
            using var mark = new SolidBrush(Mark);
            drawing.FillEllipse(Brushes.White, 8, 0, 8, 8);
            drawing.FillEllipse(mark, 9, 1, 6, 6);
        }
        return ToIcon(picture);
    }

    private static Icon ToIcon(Bitmap picture)
    {
        var handle = picture.GetHicon();
        try
        {
            using var icon = Icon.FromHandle(handle);
            return (Icon)icon.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    public static Bitmap Draw(Size size)
    {
        var picture = new Bitmap(size.Width, size.Height);
        using var drawing = Graphics.FromImage(picture);
        drawing.SmoothingMode = SmoothingMode.AntiAlias;
        drawing.PixelOffsetMode = PixelOffsetMode.Half;
        drawing.ScaleTransform(size.Width / DrawnSize, size.Height / DrawnSize);
        using var disc = new SolidBrush(Disc);
        drawing.FillEllipse(Brushes.White, 0, 0, DrawnSize, DrawnSize);
        drawing.FillEllipse(disc, 1, 1, 14, 14);
        drawing.FillRectangle(Brushes.White, 5, 3, 6, 10);
        drawing.FillRectangle(disc, 6, 4, 4, 6);
        return picture;
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
