namespace LazyControl.Core;

public sealed class Automations : IDisposable
{
    public const int MaxRules = 32;
    private static readonly TimeSpan LeaveDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Rest = TimeSpan.FromSeconds(10);
    private readonly AutomationStore _store;
    private readonly ActivityLog _log;
    private readonly ActivityDevices _devices;
    private readonly DeviceProfileStore _profiles;
    private readonly Func<string, bool> _isAway;
    private readonly Action<AutomationRule, string> _run;
    private readonly TimeProvider _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, ITimer> _leaving = [];
    private List<AutomationRule> _rules;
    private int _lastNumber;
    private bool _isOn;
    private bool _isDisposed;

    public Automations(AutomationStore store, ActivityLog log, ActivityDevices devices, DeviceProfileStore profiles, Func<string, bool> isAway,
        Action<AutomationRule, string> run, bool isOn, TimeProvider clock)
    {
        _store = store;
        _log = log;
        _devices = devices;
        _profiles = profiles;
        _isAway = isAway;
        _run = run;
        _isOn = isOn;
        _clock = clock;
        _rules = [.. store.Load()];
        _lastNumber = _rules.Count == 0 ? 0 : _rules.Max(rule => rule.Number);
        log.Added += OnAdded;
    }

    public event Action? Changed;

    public bool IsOn
    {
        get { lock (_gate) return _isOn; }
    }

    public IReadOnlyList<AutomationRule> Rules
    {
        get { lock (_gate) return [.. _rules]; }
    }

    public void SetOn(bool isOn)
    {
        lock (_gate)
        {
            _isOn = isOn;
            if (!isOn) StopWaiting();
        }
        Changed?.Invoke();
    }

    public bool Add(AutomationEvent when, string? device, AutomationAction action)
    {
        if (device is not null && _profiles.DeviceOf(device) is not { IsApproved: true }) return false;
        return Change(rules =>
        {
            var rule = new AutomationRule(_lastNumber + 1, when, device, action);
            if (rules.Count >= MaxRules || rules.Any(rule.IsSame)) return null;
            _lastNumber = rule.Number;
            return [.. rules, rule];
        });
    }

    public bool SetRule(int number, bool isOn) => Change(rules => rules.Any(rule => rule.Number == number)
        ? [.. rules.Select(rule => rule.Number == number ? rule with { IsOn = isOn } : rule)]
        : null);

    public bool Remove(int number) => Change(rules => rules.Any(rule => rule.Number == number) ? [.. rules.Where(rule => rule.Number != number)] : null);

    public void Dispose()
    {
        _log.Added -= OnAdded;
        lock (_gate)
        {
            _isDisposed = true;
            StopWaiting();
        }
    }

    private bool Change(Func<List<AutomationRule>, List<AutomationRule>?> change)
    {
        lock (_gate)
        {
            if (change(_rules) is not { } next) return false;
            _store.Save(next);
            _rules = next;
        }
        Changed?.Invoke();
        return true;
    }

    private void OnAdded(ActivityEntry entry)
    {
        if (entry.Device is not { } device || _devices.AddressOf(device.Number) is not { } address) return;
        switch (entry.Event)
        {
            case ActivityEvent.Connected:
                StopWaiting(address);
                Run(AutomationEvent.Connects, address, device.Name);
                break;
            case ActivityEvent.Disconnected:
                WaitForLeaving(address, device.Name);
                break;
            case ActivityEvent.ControlledBegan:
                Run(AutomationEvent.TakesControl, address, device.Name);
                break;
            case ActivityEvent.FilesArrived:
                Run(AutomationEvent.FilesArrive, address, device.Name);
                break;
        }
    }

    private void WaitForLeaving(string address, string name)
    {
        lock (_gate)
        {
            StopWaiting(address);
            if (!_isOn || _isDisposed) return;
            ITimer? timer = null;
            timer = _clock.CreateTimer(_ => Leave(address, name, timer), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _leaving[address] = timer;
            timer.Change(LeaveDelay, Timeout.InfiniteTimeSpan);
        }
    }

    private void Leave(string address, string name, ITimer? timer)
    {
        lock (_gate)
        {
            if (_leaving.GetValueOrDefault(address) != timer) return;
            StopWaiting(address);
        }
        if (_profiles.DeviceOf(address) is { IsApproved: true } && _isAway(address)) Run(AutomationEvent.Leaves, address, name);
    }

    private void Run(AutomationEvent what, string address, string name)
    {
        List<AutomationRule> due;
        lock (_gate)
        {
            if (!_isOn || _isDisposed) return;
            var now = _clock.GetUtcNow();
            due = [.. _rules.Where(rule => rule.IsOn && rule.When == what && IsFor(rule, address) && !(rule.Ran is { } ran && (now - ran).Duration() < Rest))];
            if (due.Count == 0) return;
            _rules = [.. _rules.Select(rule => due.Contains(rule) ? rule with { Ran = now } : rule)];
        }
        foreach (var rule in due) _run(rule, name);
        Changed?.Invoke();
    }

    private bool IsFor(AutomationRule rule, string address) =>
        rule.Device is not { } device || _profiles.DeviceOf(device) is { IsApproved: true } known && known.Has(address);

    private void StopWaiting(string address)
    {
        lock (_gate)
            if (_leaving.Remove(address, out var timer)) timer.Dispose();
    }

    private void StopWaiting()
    {
        foreach (var timer in _leaving.Values) timer.Dispose();
        _leaving.Clear();
    }
}
