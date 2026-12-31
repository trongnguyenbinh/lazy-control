using System.Diagnostics;

namespace LazyControl.Trial.Lan;

public sealed record TrialPace
{
    public int Clicks { get; init; } = 200;
    public TimeSpan ClickPause { get; init; } = TimeSpan.FromMilliseconds(100);
    public TimeSpan EchoPause { get; init; } = TimeSpan.FromMilliseconds(10);
    public TimeSpan DragTime { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan DragStep { get; init; } = TimeSpan.FromMilliseconds(100);
    public TimeSpan DragRest { get; init; } = TimeSpan.FromMilliseconds(50);
    public TimeSpan AnswerLimit { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan BusyLimit { get; init; } = TimeSpan.FromMilliseconds(250);
    public TimeSpan StopLimit { get; init; } = TimeSpan.FromSeconds(20);
    public TimeSpan LinkLimit { get; init; } = TimeSpan.FromSeconds(30);
}

public sealed record DragResult(RoundTrips Trips, TimeSpan? LiftedAfter);

public sealed class DelayTest(TouchPage page, TrialPace pace)
{
    private const int StepSize = 20;
    private const int StepsToSide = 5;
    private const int MostWaiting = 3;
    private const int MostLostInARow = 10;

    public async Task<RoundTrips> MeasureCableAsync(CancellationToken cancellationToken)
    {
        var trips = new List<TimeSpan?>();
        for (var number = 0; number < pace.Clicks; number++)
        {
            trips.Add(await page.EchoAsync(pace.AnswerLimit, cancellationToken).ConfigureAwait(false));
            CheckLost(trips);
            await Task.Delay(pace.EchoPause, cancellationToken).ConfigureAwait(false);
        }
        return new(trips);
    }

    public async Task<RoundTrips> ClickAsync(PhoneMouse mouse, CancellationToken cancellationToken)
    {
        var trips = new List<TimeSpan?>();
        for (var number = 0; number < pace.Clicks; number++)
        {
            await Task.Delay(pace.ClickPause, cancellationToken).ConfigureAwait(false);
            page.Drain();
            var start = Stopwatch.GetTimestamp();
            await mouse.PressAsync().ConfigureAwait(false);
            trips.Add(await AnswerAsync(start, TouchSignal.Down, cancellationToken).ConfigureAwait(false));
            await mouse.ReleaseAsync().ConfigureAwait(false);
            await page.WaitAsync(pace.AnswerLimit, cancellationToken, TouchSignal.Up, TouchSignal.Cancelled).ConfigureAwait(false);
            CheckLost(trips);
        }
        return new(trips);
    }

    public async Task<DragResult> DragAsync(PhoneMouse mouse, CancellationToken cancellationToken)
    {
        var trips = new List<TimeSpan?>();
        page.Drain();
        await mouse.PressAsync().ConfigureAwait(false);
        if (await page.WaitAsync(pace.AnswerLimit, cancellationToken, TouchSignal.Down).ConfigureAwait(false) is null)
            throw new TrialException("The device did not press the left button.");
        await Task.Delay(pace.DragStep, cancellationToken).ConfigureAwait(false);
        var drag = Stopwatch.StartNew();
        for (var number = 0; drag.Elapsed < pace.DragTime; number++)
        {
            if (page.Drain().Any(IsLift)) return new(new(trips), drag.Elapsed);
            var start = Stopwatch.GetTimestamp();
            await mouse.MoveAsync(StepAt(number), 0).ConfigureAwait(false);
            var heard = await page.WaitAsync(pace.AnswerLimit, cancellationToken, TouchSignal.Move, TouchSignal.Up, TouchSignal.Cancelled)
                .ConfigureAwait(false);
            if (heard is { } ended && IsLift(ended.Signal)) return new(new(trips.Append(null)), drag.Elapsed);
            trips.Add(heard is { } moved ? Stopwatch.GetElapsedTime(start, moved.At) : null);
            var rest = pace.DragStep - Stopwatch.GetElapsedTime(start);
            await Task.Delay(rest > pace.DragRest ? rest : pace.DragRest, cancellationToken).ConfigureAwait(false);
        }
        var isLifted = page.Drain().Any(IsLift);
        await mouse.ReleaseAsync().ConfigureAwait(false);
        await page.WaitAsync(pace.AnswerLimit, cancellationToken, TouchSignal.Up, TouchSignal.Cancelled).ConfigureAwait(false);
        return new(new(trips), isLifted ? drag.Elapsed : null);
    }

    public Task ClickWithoutPauseAsync(PhoneMouse mouse, CancellationToken cancellationToken) => KeepBusyAsync(async () =>
    {
        await mouse.PressAsync().ConfigureAwait(false);
        await mouse.ReleaseAsync().ConfigureAwait(false);
    }, cancellationToken);

    public Task ScrollWithoutPauseAsync(PhoneMouse mouse, CancellationToken cancellationToken) =>
        KeepBusyAsync(() => mouse.ScrollAsync(1), cancellationToken);

    private async Task KeepBusyAsync(Func<Task> act, CancellationToken cancellationToken)
    {
        var missing = MostWaiting;
        while (true)
        {
            for (; missing > 0; missing--)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await act().ConfigureAwait(false);
            }
            var heard = await page.WaitAsync(pace.BusyLimit, cancellationToken, TouchSignal.Up, TouchSignal.Cancelled).ConfigureAwait(false);
            missing = heard is null ? MostWaiting : 1;
        }
    }

    private async Task<TimeSpan?> AnswerAsync(long start, TouchSignal expected, CancellationToken cancellationToken) =>
        await page.WaitAsync(pace.AnswerLimit, cancellationToken, expected, TouchSignal.Cancelled).ConfigureAwait(false) is { } heard
        && heard.Signal == expected ? Stopwatch.GetElapsedTime(start, heard.At) : null;

    private void CheckLost(List<TimeSpan?> trips)
    {
        if (trips.Count >= MostLostInARow && trips.TakeLast(MostLostInARow).All(trip => trip is null))
            throw new TrialException($"Stopped: {MostLostInARow} in a row were lost, after {trips.Count} of {pace.Clicks}.");
    }

    private static bool IsLift(TouchSignal signal) => signal is TouchSignal.Up or TouchSignal.Cancelled;

    private static int StepAt(int number) => (number + StepsToSide) / (2 * StepsToSide) % 2 == 0 ? StepSize : -StepSize;
}
