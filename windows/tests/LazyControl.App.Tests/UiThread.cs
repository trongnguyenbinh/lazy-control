using System.Diagnostics;
using System.Windows.Threading;

namespace LazyControl.AppTests;

internal static class UiThread
{
    public static void Receive(UiBridge bridge, string json)
    {
        Dispatcher.CurrentDispatcher.Invoke(() => bridge.Receive(json, []));
        Pump();
    }

    public static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    public static bool Until(Func<bool> isTrue, int milliseconds)
    {
        var waited = Stopwatch.StartNew();
        while (!isTrue())
        {
            if (waited.ElapsedMilliseconds > milliseconds) return false;
            Pump();
            Thread.Sleep(5);
        }
        return true;
    }
}
