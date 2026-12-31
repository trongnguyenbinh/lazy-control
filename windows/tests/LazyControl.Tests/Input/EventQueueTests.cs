using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class EventQueueTests
{
    [Fact]
    public async Task Motion_merges_but_a_quick_click_survives()
    {
        var queue = new EventQueue();
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 2, 1));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 3, 1));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.Left, 0, 0));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 0, 0));

        var move = await queue.DequeueAsync(CancellationToken.None);
        Assert.Equal(5, move.Dx);
        Assert.Equal(2, move.Dy);
        Assert.Equal(MouseButtons.Left, (await queue.DequeueAsync(CancellationToken.None)).Buttons);
        Assert.Equal(MouseButtons.None, (await queue.DequeueAsync(CancellationToken.None)).Buttons);
    }

    [Fact]
    public async Task Motion_never_jumps_over_a_key()
    {
        var queue = new EventQueue();
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 1, 0));
        queue.Enqueue(new InputEvent(EventKind.Keyboard, Hid.Keyboard(Modifiers.None, 4)));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 1, 0));

        Assert.Equal(EventKind.Mouse, (await queue.DequeueAsync(CancellationToken.None)).Kind);
        Assert.Equal(EventKind.Keyboard, (await queue.DequeueAsync(CancellationToken.None)).Kind);
        Assert.Equal(1, (await queue.DequeueAsync(CancellationToken.None)).Dx);
    }

    [Fact]
    public async Task Motion_never_merges_into_a_button_change()
    {
        var queue = new EventQueue();
        queue.Enqueue(InputEvent.Mouse(MouseButtons.Left, 0, 0));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 0, 0));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 4, 1));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 5, 1));

        Assert.Equal(InputEvent.Mouse(MouseButtons.Left, 0, 0), await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(InputEvent.Mouse(MouseButtons.None, 0, 0), await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(InputEvent.Mouse(MouseButtons.None, 9, 2), await queue.DequeueAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Dropping_motion_keeps_buttons_wheel_and_keys()
    {
        var queue = new EventQueue();
        queue.Enqueue(InputEvent.Mouse(MouseButtons.None, 7, -3, 2, 1));
        queue.Enqueue(InputEvent.Mouse(MouseButtons.Left, 0, 0));
        queue.Enqueue(new InputEvent(EventKind.Leave));

        queue.DropMotion();

        Assert.Equal(InputEvent.Mouse(MouseButtons.None, 0, 0, 2, 1), await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(InputEvent.Mouse(MouseButtons.Left, 0, 0), await queue.DequeueAsync(CancellationToken.None));
        Assert.Equal(EventKind.Leave, (await queue.DequeueAsync(CancellationToken.None)).Kind);
    }

    [Fact]
    public async Task Return_is_pending_until_it_is_taken()
    {
        var queue = new EventQueue();
        queue.Enqueue(new InputEvent(EventKind.Next));
        Assert.False(queue.ReturnPending);
        queue.Enqueue(new InputEvent(EventKind.Leave));
        queue.Enqueue(new InputEvent(EventKind.Next));

        await queue.DequeueAsync(CancellationToken.None);
        Assert.True(queue.ReturnPending);
        await queue.DequeueAsync(CancellationToken.None);
        Assert.False(queue.ReturnPending);
    }
}
