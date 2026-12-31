using LazyControl.Core;

namespace LazyControl;

public sealed class HeaderStatus(Func<bool> linkIsOn)
{
    private static readonly HashSet<MessageId> ShownDuringControl =
    [
        MessageId.PasteEmpty, MessageId.PasteFailed, MessageId.PasteCut, MessageId.PasteSkipped, MessageId.PasteCutAndSkipped,
        MessageId.PhoneMouseOnly, MessageId.NotWhileControlled
    ];
    private readonly object _gate = new();
    private StatusMessage _shown = new(MessageId.Starting);
    private StatusMessage _normal = new(MessageId.Starting);
    private StatusMessage? _passing;
    private string? _target;
    private bool _isRefused;
    private bool _isWithoutBluetooth;

    public StatusMessage Shown
    {
        get
        {
            lock (_gate) return _shown;
        }
    }

    public StatusMessage? Passing
    {
        get
        {
            lock (_gate) return _isRefused ? null : _passing;
        }
    }

    public StatusMessage? Refused
    {
        get
        {
            lock (_gate) return _isRefused ? _passing : null;
        }
    }

    public StatusMessage Normal
    {
        get
        {
            lock (_gate) return _isWithoutBluetooth && linkIsOn() ? new(MessageId.ReadyForPcs) : _normal;
        }
    }

    public void Settle(StatusMessage normal, bool isWithoutBluetooth = false)
    {
        lock (_gate) (_normal, _isWithoutBluetooth) = (normal, isWithoutBluetooth);
    }

    public void Show(StatusMessage message)
    {
        lock (_gate) _shown = message;
    }

    public bool Pass(StatusMessage notice)
    {
        if (!ShownDuringControl.Contains(notice.Id)) return false;
        lock (_gate) (_passing, _isRefused) = (notice, false);
        return true;
    }

    public void Refuse(StatusMessage reason)
    {
        lock (_gate)
            if (_target is null) (_passing, _isRefused) = (reason, true);
    }

    public bool EndPassing(StatusMessage notice)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(_passing, notice)) return false;
            _passing = null;
            return true;
        }
    }

    public void TargetIs(string? target)
    {
        lock (_gate)
        {
            if (_target != target) _passing = null;
            _target = target;
        }
    }

    public bool End(StatusMessage ended)
    {
        lock (_gate)
        {
            var isReasonEnded = _isRefused && _passing == ended;
            if (isReasonEnded) _passing = null;
            if (_shown != ended) return isReasonEnded;
            _shown = Normal;
            return true;
        }
    }
}
