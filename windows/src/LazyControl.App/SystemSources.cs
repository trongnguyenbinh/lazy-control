using LazyControl.Core;

namespace LazyControl;

public sealed class NoSystemNotices : ISystemNotices
{
    public NoticeAccess Access => NoticeAccess.NotAvailable;
    public IReadOnlyList<SystemNotice>? Present => null;

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public void SetOn(bool on)
    {
    }

    public void Check()
    {
    }

    public Task AskAsync() => Task.CompletedTask;

    public bool Dismiss(string key) => false;

    public void Dispose()
    {
    }
}

public sealed class NoSystemPlayers : ISystemPlayers
{
    public SystemPlayer? Current => null;

    public event Action? Changed
    {
        add { }
        remove { }
    }

    public void SetOn(bool on)
    {
    }

    public void Act(string appId, PlayerAction action, TimeSpan? position)
    {
    }

    public void Dispose()
    {
    }
}
