using System.Collections.Concurrent;
using LazyControl.Core;

namespace LazyControl.Tests.Notices;

internal sealed class FakeNotices : ISystemNotices
{
    public NoticeAccess Access { get; private set; } = NoticeAccess.Allowed;
    public IReadOnlyList<SystemNotice>? Present { get; private set; } = [];
    public bool IsOn { get; private set; }
    public bool CanDismiss { get; set; } = true;
    public ConcurrentQueue<string> Dismissed { get; } = [];

    public event Action? Changed;

    public void SetOn(bool on) => IsOn = on;

    public void Check()
    {
    }

    public Task AskAsync() => Task.CompletedTask;

    public bool Dismiss(string key)
    {
        if (!CanDismiss) return false;
        Dismissed.Enqueue(key);
        return true;
    }

    public void Show(params SystemNotice[] notices)
    {
        Present = notices;
        Changed?.Invoke();
    }

    public void SetAccess(NoticeAccess access)
    {
        Access = access;
        if (access != NoticeAccess.Allowed) Present = null;
        Changed?.Invoke();
    }

    public void Dispose()
    {
    }
}

internal sealed class FakePlayers : ISystemPlayers
{
    public SystemPlayer? Current { get; private set; }
    public bool IsOn { get; private set; }
    public ConcurrentQueue<string> ActedOn { get; } = [];
    public ConcurrentQueue<(PlayerAction Action, TimeSpan? Position)> Acts { get; } = [];

    public event Action? Changed;

    public void SetOn(bool on) => IsOn = on;

    public void Act(string appId, PlayerAction action, TimeSpan? position)
    {
        ActedOn.Enqueue(appId);
        Acts.Enqueue((action, position));
    }

    public void ChangeUnnoticed(SystemPlayer player) => Current = player;

    public void Show(SystemPlayer? player)
    {
        Current = player;
        Changed?.Invoke();
    }

    public void Dispose()
    {
    }
}
