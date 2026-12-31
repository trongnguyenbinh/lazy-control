using System.Diagnostics;
using LazyControl.Core;

namespace LazyControl.Trial.Lan;

public sealed class LanTrial(TrialPc pc, Adb adb, TrialPace pace, Action<string> print)
{
    private const int StopRounds = 10;
    private static readonly TimeSpan PageLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan StateLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HalfOfClicks = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan MostOfClicks = TimeSpan.FromMilliseconds(120);
    private static readonly TimeSpan MostOfDrag = TimeSpan.FromMilliseconds(150);

    public async Task PairAsync(ConfirmPairing confirm, CancellationToken cancellationToken)
    {
        var host = await adb.AddressAsync(cancellationToken).ConfigureAwait(false);
        print($"Pairing with the device at {host}.");
        await pc.PairAsync(host, PcDiscovery.Port, confirm, cancellationToken).ConfigureAwait(false);
        print($"Paired. On the device, open Mouse of this PC on the card of {TrialPc.Name} and turn on This PC can control this device.");
    }

    public Task ClickAsync(CancellationToken cancellationToken) => MeasureAsync(async (test, mouse, cable, stop) =>
    {
        print($"Sending {pace.Clicks} clicks.");
        Show("Clicks", await test.ClickAsync(mouse, stop).ConfigureAwait(false), cable,
            $"half under {HalfOfClicks.TotalMilliseconds} ms and 95 % under {MostOfClicks.TotalMilliseconds} ms", own => own.IsWithin(HalfOfClicks, MostOfClicks));
    }, cancellationToken);

    public Task DragAsync(CancellationToken cancellationToken) => MeasureAsync(async (test, mouse, cable, stop) =>
    {
        print($"Dragging for {RoundTrips.Seconds(pace.DragTime)}.");
        var drag = await test.DragAsync(mouse, stop).ConfigureAwait(false);
        print(drag.LiftedAfter is { } time ? $"The finger was lifted or cancelled after {RoundTrips.Seconds(time)}." : "The finger stayed down.");
        Show("Drag", drag.Trips, cable, $"95 % under {MostOfDrag.TotalMilliseconds} ms and the finger stays down",
            own => drag.LiftedAfter is null && own.IsWithin(null, MostOfDrag));
    }, cancellationToken);

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        var address = await ConnectAsync(cancellationToken).ConfigureAwait(false);
        await WithPortAsync(async port =>
        {
            for (var round = 0; round < 2 * StopRounds; round++)
                await StopRoundAsync(address, port, round, cancellationToken).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task StopRoundAsync(string address, int port, int round, CancellationToken cancellationToken)
    {
        var isClicking = round < StopRounds;
        var name = $"{(isClicking ? "Clicks" : "Scrolling")} {round % StopRounds + 1} of {StopRounds}";
        using var page = await OpenPageAsync(address, port, cancellationToken).ConfigureAwait(false);
        var test = new DelayTest(page, pace);
        var control = new Stopwatch();
        var isTakenBack = await ControlAsync(address, async (mouse, stop) =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(pace.StopLimit);
            print($"{name}: touch Stop on the sign now.");
            control.Start();
            try
            {
                await (isClicking ? test.ClickWithoutPauseAsync(mouse, limit.Token) : test.ScrollWithoutPauseAsync(mouse, limit.Token)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested && limit.IsCancellationRequested)
            {
                return;
            }
        }, cancellationToken).ConfigureAwait(false);
        control.Stop();
        if (!isTakenBack)
        {
            print($"{name}: control did not end within {RoundTrips.Seconds(pace.StopLimit)}. Failed.");
            return;
        }
        var isStopped = await pc.WaitStoppedAsync(address, StateLimit, cancellationToken).ConfigureAwait(false);
        print($"{name}: the device ended control after {RoundTrips.Seconds(control.Elapsed)}{(isStopped ? "." : ", but it still allows control. This was not Stop. Failed.")}");
    }

    private async Task MeasureAsync(Func<DelayTest, PhoneMouse, RoundTrips, CancellationToken, Task> measure, CancellationToken cancellationToken)
    {
        var address = await ConnectAsync(cancellationToken).ConfigureAwait(false);
        await WithPortAsync(async port =>
        {
            using var page = await OpenPageAsync(address, port, cancellationToken).ConfigureAwait(false);
            var test = new DelayTest(page, pace);
            var cable = await test.MeasureCableAsync(cancellationToken).ConfigureAwait(false);
            print($"Cable, there and back: {cable}");
            if (cable.Half is null) throw new TrialException("The cable loses too many answers for a measurement.");
            if (await ControlAsync(address, (mouse, stop) => measure(test, mouse, cable, stop), cancellationToken).ConfigureAwait(false))
                throw new TrialException("The device ended control before the measurement was complete.");
            print("The cable charges the device, which can keep its Wi-Fi more awake than on battery.");
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> ConnectAsync(CancellationToken cancellationToken)
    {
        var address = pc.Phone ?? throw new TrialException("No device is paired yet. Run the command pair first.");
        pc.SetHost(address, await adb.AddressAsync(cancellationToken).ConfigureAwait(false), PcDiscovery.Port);
        return address;
    }

    private async Task WithPortAsync(Func<int, Task> use, CancellationToken cancellationToken)
    {
        var port = await adb.ForwardAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await use(port).ConfigureAwait(false);
        }
        finally
        {
            await RemoveAsync(port).ConfigureAwait(false);
        }
    }

    private async Task RemoveAsync(int port)
    {
        try
        {
            await adb.RemoveAsync(port).ConfigureAwait(false);
        }
        catch (TrialException error)
        {
            print(error.Message);
        }
    }

    private async Task<TouchPage> OpenPageAsync(string address, int port, CancellationToken cancellationToken)
    {
        await pc.WaitReadyAsync(address, pace.LinkLimit, print, cancellationToken).ConfigureAwait(false);
        await adb.OpenPageAsync(cancellationToken).ConfigureAwait(false);
        return await TouchPage.OpenAsync(port, PageLimit, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> ControlAsync(string address, Func<PhoneMouse, CancellationToken, Task> use, CancellationToken cancellationToken)
    {
        using var mouse = new PhoneMouse(pc.Port, pc.Entrance, address);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, mouse.Ended);
        try
        {
            await mouse.EnterAsync().ConfigureAwait(false);
            await use(mouse, stop.Token).ConfigureAwait(false);
            return false;
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested && (error is OperationCanceledException or IOException or ObjectDisposedException
            || mouse.Ended.IsCancellationRequested && error is TrialException))
        {
            return mouse.IsTakenBack ? true : throw new TrialException("The connection to the device was lost.");
        }
        finally
        {
            await mouse.LeaveAsync().ConfigureAwait(false);
            if (mouse.WasBlocked) print("Android did not take some of the input.");
        }
    }

    private void Show(string name, RoundTrips trips, RoundTrips cable, string limit, Func<RoundTrips, bool> isWithin)
    {
        var way = cable.Half.GetValueOrDefault() / 2;
        var own = trips.Without(way);
        print($"{name}, with the cable: {trips}");
        print($"{name}, without the {RoundTrips.Text(way)} of the way back through the cable: {own}");
        print("These times run from the report of the PC to the touch on the device, one way. The design calls its limit a round trip.");
        print($"Limit: {limit}: {(isWithin(own) ? "passes" : "does not pass")}.");
    }
}
