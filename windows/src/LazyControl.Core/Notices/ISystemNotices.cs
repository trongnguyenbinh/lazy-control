namespace LazyControl.Core;

public enum NoticeAccess { NotAsked, Allowed, Refused, NotAvailable }

public sealed record SystemNotice(string Key, string AppId, string App, string? Title, string? Text, DateTimeOffset Time, byte[]? Icon = null)
{
    public override string ToString() => nameof(SystemNotice);
}

public interface ISystemNotices : IDisposable
{
    NoticeAccess Access { get; }
    IReadOnlyList<SystemNotice>? Present { get; }
    event Action? Changed;
    void SetOn(bool on);
    void Check();
    Task AskAsync();
    bool Dismiss(string key);
}
