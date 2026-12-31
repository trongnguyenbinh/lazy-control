namespace LazyControl.Core;

public static class Calibrator
{
    private const int PinCounts = 32767;
    private const int StepCounts = 4;
    private const int StepMs = 10;
    private const int SettleMs = 300;
    private const int ReactionMs = 250;
    private const int MinCounts = 50;

    public static async Task<(int Width, int Height)> RunAsync(Func<int, int, Task> move, Func<Task> nextClick,
        Func<int, Task> pause, Func<long> nowMs, CancellationToken cancellationToken)
    {
        var width = await MeasureAsync(StepCounts, 0);
        var height = await MeasureAsync(0, StepCounts);
        return (width, height);

        async Task<int> MeasureAsync(int dx, int dy)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await move(-PinCounts, -PinCounts).WaitAsync(cancellationToken);
            await pause(SettleMs);
            var clicked = nextClick();
            var started = nowMs();
            var total = 0;
            while (!clicked.IsCompleted)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await move(dx, dy).WaitAsync(cancellationToken);
                total += StepCounts;
                await pause(StepMs);
            }
            await clicked;
            var elapsed = Math.Max(1, nowMs() - started);
            var counts = total - (int)(total * (long)ReactionMs / elapsed);
            return counts >= MinCounts
                ? counts
                : throw new InvalidOperationException("The edge was confirmed too early.");
        }
    }
}
