namespace LazyControl.Core;

public sealed class InputRouter(Action<InputEvent> emit)
{
    private enum Owner { Pc, Device, Nobody }

    private const int WheelNotch = 120;
    private const int ScanCtrl = 0x1D, ScanLeftShift = 0x2A, ScanRightShift = 0x36, ScanAlt = 0x38, ScanDelete = 0x53, ScanScrollLock = 0x46;
    private const int VkCapsLock = 0x14, VkQ = 0x51, VkR = 0x52, VkV = 0x56;
    private readonly object _gate = new();
    private readonly Dictionary<int, Owner> _keys = new();
    private readonly Dictionary<MouseButtons, Owner> _buttonOwners = new();
    private readonly List<byte> _usages = [];
    private MouseButtons _buttons;
    private bool _consumerHeld;
    private int _wheelRest;
    private int _panRest;
    private volatile bool _remote;
    private volatile bool _controlled;

    public bool Remote => _remote;

    public bool Controlled
    {
        get => _controlled;
        set => _controlled = value;
    }

    public bool Dragging
    {
        get
        {
            lock (_gate) return _buttonOwners.ContainsValue(Owner.Pc);
        }
    }

    public bool Holds(CrossingKey key)
    {
        lock (_gate)
        {
            return key switch
            {
                CrossingKey.Ctrl => IsHeld(ScanCtrl),
                CrossingKey.Shift => IsHeld(ScanLeftShift) || IsHeld(ScanRightShift),
                CrossingKey.Alt => IsHeld(ScanAlt),
                _ => true
            };
        }
    }

    public void SetRemote(bool remote)
    {
        lock (_gate)
        {
            _remote = remote;
            Forget();
        }
    }

    public bool TryCapture(Func<bool> allowed)
    {
        lock (_gate)
        {
            if (!allowed()) return false;
            _remote = true;
            Forget();
            return true;
        }
    }

    public void Return()
    {
        lock (_gate)
        {
            _remote = false;
            Forget();
            emit(new(EventKind.Leave));
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            Forget();
            _keys.Clear();
            _buttonOwners.Clear();
        }
    }

    public bool Key(int keyId, int virtualKey, bool down)
    {
        lock (_gate)
        {
            if (!down)
            {
                if (!_keys.Remove(keyId, out var owner)) return false;
                if (owner == Owner.Device) Change(keyId, virtualKey, false);
                return owner != Owner.Pc;
            }

            if (IsHeld(ScanCtrl) && IsHeld(ScanAlt) && IsEither(keyId, ScanDelete))
            {
                LeaveForSecureDesktop();
                return false;
            }

            if (_keys.TryGetValue(keyId, out var holder)) return holder != Owner.Pc;
            if (Hotkey(keyId, virtualKey) is { } hotkey)
            {
                if (hotkey == EventKind.Leave) _remote = false;
                ReleaseHeld(hotkey is EventKind.Leave or EventKind.Next);
                Forget();
                _keys[keyId] = Owner.Nobody;
                emit(new(hotkey));
                return true;
            }

            _keys[keyId] = _remote ? Owner.Device : Owner.Pc;
            if (_remote) Change(keyId, virtualKey, true);
            return _remote;
        }
    }

    public bool Button(MouseButtons button, bool down)
    {
        lock (_gate)
        {
            Owner owner;
            if (down)
            {
                owner = _remote ? Owner.Device : Owner.Pc;
                _buttonOwners[button] = owner;
            }
            else if (!_buttonOwners.Remove(button, out owner))
            {
                return false;
            }

            if (owner == Owner.Device)
            {
                _buttons = down ? _buttons | button : _buttons & ~button;
                emit(InputEvent.Mouse(_buttons, 0, 0));
            }
            return owner != Owner.Pc;
        }
    }

    public bool Move(int dx, int dy)
    {
        lock (_gate)
        {
            if (!_remote) return false;
            if (dx != 0 || dy != 0) emit(InputEvent.Mouse(_buttons, dx, dy));
            return true;
        }
    }

    public bool Wheel(int delta, bool horizontal)
    {
        lock (_gate)
        {
            if (!_remote) return false;
            if (horizontal)
            {
                var pan = Notches(ref _panRest, delta);
                if (pan != 0) emit(InputEvent.Mouse(_buttons, 0, 0, 0, pan));
            }
            else
            {
                var wheel = Notches(ref _wheelRest, delta);
                if (wheel != 0) emit(InputEvent.Mouse(_buttons, 0, 0, wheel));
            }
            return true;
        }
    }

    private static int Notches(ref int rest, int delta)
    {
        if (Math.Sign(rest) != Math.Sign(delta)) rest = 0;
        rest += delta;
        var notches = rest / WheelNotch;
        rest -= notches * WheelNotch;
        return notches;
    }

    private static bool IsEither(int keyId, int scan) =>
        keyId == KeyMap.Id(scan, false) || keyId == KeyMap.Id(scan, true);

    private bool IsHeld(int scan) =>
        _keys.ContainsKey(KeyMap.Id(scan, false)) || _keys.ContainsKey(KeyMap.Id(scan, true));

    private void LeaveForSecureDesktop()
    {
        if (_remote)
        {
            _remote = false;
            ReleaseHeld(true);
            emit(new(EventKind.Leave));
        }
        Reset();
    }

    private EventKind? Hotkey(int keyId, int virtualKey)
    {
        if (!IsHeld(ScanCtrl) || !IsHeld(ScanAlt)) return null;
        if (keyId == KeyMap.Id(ScanScrollLock, false)) return EventKind.ToggleLock;
        return virtualKey switch
        {
            VkCapsLock => EventKind.Next,
            VkQ when _remote => EventKind.Leave,
            VkQ when _controlled => EventKind.Reclaim,
            VkR when _remote => EventKind.Rotate,
            VkV when _remote => EventKind.Paste,
            _ => null
        };
    }

    private void Change(int keyId, int virtualKey, bool down)
    {
        if (KeyMap.TryGetConsumer(virtualKey, out var consumer))
        {
            _consumerHeld = down;
            emit(new(EventKind.Consumer, Hid.Consumer(down ? consumer : (ushort)0)));
            return;
        }
        if (!KeyMap.TryGetUsage(keyId, out var usage)) return;
        if (down) _usages.Add(usage);
        else _usages.Remove(usage);

        var modifiers = Modifiers.None;
        foreach (var held in _usages)
            if (held >= Hid.FirstModifierUsage) modifiers |= (Modifiers)(1 << (held - Hid.FirstModifierUsage));
        emit(new(EventKind.Keyboard,
            Hid.Keyboard(modifiers, _usages.Where(held => held < Hid.FirstModifierUsage).ToArray())));
    }

    private void ReleaseHeld(bool endsControl)
    {
        if (_usages.Count > 0) emit(new(EventKind.Keyboard, Hid.Keyboard(Modifiers.None)));
        if (_buttons != MouseButtons.None) emit(InputEvent.Mouse(MouseButtons.None, 0, 0) with { IsAbandoned = endsControl });
        if (_consumerHeld) emit(new(EventKind.Consumer, Hid.Consumer(0)));
    }

    private void Forget()
    {
        foreach (var (id, owner) in _keys.ToList())
            if (owner == Owner.Device) _keys[id] = Owner.Nobody;
        foreach (var (button, owner) in _buttonOwners.ToList())
            if (owner == Owner.Device) _buttonOwners[button] = Owner.Nobody;
        _usages.Clear();
        _buttons = MouseButtons.None;
        _consumerHeld = false;
        _wheelRest = _panRest = 0;
    }
}
