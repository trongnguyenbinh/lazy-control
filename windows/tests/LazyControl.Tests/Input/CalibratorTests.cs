using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class CalibratorTests
{
    [Fact]
    public async Task Measures_each_axis_and_subtracts_reaction_time()
    {
        long now = 0;
        var moved = 0;
        var click = new TaskCompletionSource();
        var axis = 0;
        int[] targets = [400, 240];

        Task Move(int dx, int dy)
        {
            if (dx < 0)
            {
                moved = 0;
                return Task.CompletedTask;
            }
            moved += dx + dy;
            if (moved >= targets[axis])
            {
                axis++;
                click.TrySetResult();
            }
            return Task.CompletedTask;
        }

        Task NextClick()
        {
            click = new TaskCompletionSource();
            return click.Task;
        }

        Task Pause(int ms)
        {
            now += ms;
            return Task.CompletedTask;
        }

        var (width, height) = await Calibrator.RunAsync(Move, NextClick, Pause, () => now, CancellationToken.None);

        Assert.Equal(300, width);
        Assert.Equal(140, height);
    }

    [Fact]
    public async Task Confirming_too_early_is_refused() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => Calibrator.RunAsync(
            (_, _) => Task.CompletedTask, () => Task.CompletedTask,
            _ => Task.CompletedTask, () => 0, CancellationToken.None));

    [Fact]
    public async Task Cancelling_stops_the_pointer()
    {
        using var cancel = new CancellationTokenSource();
        var moves = 0;

        Task Move(int dx, int dy)
        {
            if (++moves == 4) cancel.Cancel();
            return Task.CompletedTask;
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Calibrator.RunAsync(
            Move, () => new TaskCompletionSource().Task,
            _ => Task.CompletedTask, () => 0, cancel.Token));

        Assert.Equal(4, moves);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Cancelling_ends_a_stalled_send(int stalledMove)
    {
        using var cancel = new CancellationTokenSource();
        var moves = 0;
        var run = Calibrator.RunAsync(
            (_, _) => ++moves == stalledMove ? new TaskCompletionSource().Task : Task.CompletedTask,
            () => new TaskCompletionSource().Task,
            _ => Task.CompletedTask, () => 0, cancel.Token);

        cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(stalledMove, moves);
    }
}
