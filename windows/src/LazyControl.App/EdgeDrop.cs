using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using LazyControl.Core;

namespace LazyControl;

public sealed class EdgeDrop : Window
{
    private const int ExtendedStyle = -20;
    private const int ToolWindow = 0x80;
    private const int NoActivate = 0x08000000;
    private const uint KeepInactive = 0x0010;
    private const uint ShowIt = 0x0040;
    private const byte Hidden = 1;
    private static readonly IntPtr AboveAll = -1;
    private readonly Action<string> _invite;
    private readonly Action<FlickTarget, IReadOnlyList<string>> _send;
    private readonly IntPtr _handle;
    private FlickTarget? _target;

    public EdgeDrop(Action<string> invite, Action<FlickTarget, IReadOnlyList<string>> send)
    {
        _invite = invite;
        _send = send;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        AllowDrop = true;
        Light(false);
        _handle = new WindowInteropHelper(this).EnsureHandle();
        SetWindowLong(_handle, ExtendedStyle, GetWindowLong(_handle, ExtendedStyle) | ToolWindow | NoActivate);
    }

    public void ShowAt(FlickTarget? target)
    {
        if (target == _target) return;
        _target = target;
        Light(false);
        if (target is null)
        {
            Hide();
            return;
        }
        Show();
        Place();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Place);
    }

    protected override void OnClosing(CancelEventArgs e) => e.Cancel = true;

    protected override void OnDragEnter(DragEventArgs e)
    {
        Answer(e);
        if (e.Effects == DragDropEffects.None || _target is not { } target) return;
        Light(true);
        _invite(target.Name);
    }

    protected override void OnDragOver(DragEventArgs e) => Answer(e);

    protected override void OnDragLeave(DragEventArgs e) => Light(false);

    protected override void OnDrop(DragEventArgs e)
    {
        Answer(e);
        Light(false);
        if (_target is { } receiver && e.Effects != DragDropEffects.None && Files(e.Data) is { Length: > 0 } paths)
            _send(receiver, paths);
    }

    private static string[]? Files(IDataObject data)
    {
        try
        {
            return data.GetData(DataFormats.FileDrop) as string[];
        }
        catch (ExternalException)
        {
            return null;
        }
    }

    private static bool HasFiles(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop);
        }
        catch (ExternalException)
        {
            return false;
        }
    }

    private void Place()
    {
        if (_target is { Strip: var strip })
            SetWindowPos(_handle, AboveAll, strip.Left, strip.Top, strip.Width, strip.Height, KeepInactive | ShowIt);
    }

    private static void Answer(DragEventArgs e)
    {
        e.Effects = HasFiles(e.Data) ? e.AllowedEffects & DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Light(bool on)
    {
        var color = SystemParameters.WindowGlassColor;
        Background = new SolidColorBrush(Color.FromArgb(on ? byte.MaxValue : Hidden, color.R, color.G, color.B));
    }

    [DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
}
