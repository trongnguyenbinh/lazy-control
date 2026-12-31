using LazyControl.Core;

namespace LazyControl;

public sealed class ClipboardCenter : IDisposable
{
    private const string SharedValue = "SharedClipboard";
    private const string KeptValue = "KeepClipboard";
    private readonly AppInstance _instance;
    private readonly ClipboardSharing _sharing;
    private readonly Func<ClipboardHistory, ISystemClipboard> _open;
    private readonly HistoryExpiry _expiry;
    private ISystemClipboard? _clipboard;

    public ClipboardCenter(AppInstance instance, ClipboardSharing sharing, Func<ClipboardHistory, ISystemClipboard> open)
    {
        _instance = instance;
        _sharing = sharing;
        _open = open;
        _expiry = new(History, TimeProvider.System);
        IsShared = instance.ReadSwitch(SharedValue);
        IsKept = instance.ReadSwitch(KeptValue);
    }

    public ClipboardHistory History { get; } = new(TimeProvider.System);
    public bool IsShared { get; private set; }
    public bool IsKept { get; private set; }

    public event Action? Changed;

    public void Start() => Apply();

    public void SetShared(bool isShared)
    {
        _instance.Write(SharedValue, isShared ? 1 : 0);
        IsShared = isShared;
        Apply();
    }

    public void SetKept(bool isKept)
    {
        _instance.Write(KeptValue, isKept ? 1 : 0);
        IsKept = isKept;
        Apply();
    }

    public void Copy(string id, Action copied)
    {
        if (History.Find("").FirstOrDefault(entry => entry.Id == id) is { } entry) _clipboard?.Copy(entry, copied);
    }

    public void RemoveExpired() => _expiry.RemoveExpired();

    public void Dispose()
    {
        _clipboard?.Dispose();
        _clipboard = null;
        _expiry.Dispose();
    }

    private void Apply()
    {
        if (IsShared || IsKept)
        {
            _clipboard ??= _open(History);
            _clipboard.Share(IsShared);
            _clipboard.Keep(IsKept);
        }
        else
        {
            _clipboard?.Dispose();
            _clipboard = null;
        }
        _sharing.SetOn(IsShared);
        Changed?.Invoke();
    }
}
