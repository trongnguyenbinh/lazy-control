namespace LazyControl.Core;

public enum PhoneStepKind { Mouse, Report, Text, Release }

public sealed class PhoneStep(PhoneStepKind kind)
{
    public PhoneStepKind Kind => kind;
    public byte Id { get; init; }
    public byte[] Report { get; init; } = [];
    public MouseButtons Buttons { get; init; }
    public int Dx { get; init; }
    public int Dy { get; init; }
    public int Wheel { get; init; }
    public int Pan { get; init; }
    public string Text { get; init; } = "";
    public bool IsChange { get; init; }

    public PhoneStep? With(PhoneStep next) => next.IsChange || kind != PhoneStepKind.Mouse || next.Kind != PhoneStepKind.Mouse || IsChange ? null
        : new(PhoneStepKind.Mouse)
        {
            Buttons = Buttons, Dx = Sum(Dx, next.Dx), Dy = Sum(Dy, next.Dy), Wheel = Sum(Wheel, next.Wheel), Pan = Sum(Pan, next.Pan)
        };

    private static int Sum(int one, int other) => (int)Math.Clamp((long)one + other, -MaxDistance, MaxDistance);

    private const long MaxDistance = 1_000_000;
}

public sealed class PhoneInput
{
    private const int MaxChanges = 2000;
    private const int MaxText = 10_000;
    private const int TextAtOnce = 100;
    private readonly LinkedList<PhoneStep> _waiting = new();
    private readonly SemaphoreSlim _ready = new(0);
    private readonly object _gate = new();
    private byte[] _keys = [];
    private byte[] _media = [];
    private MouseButtons _buttons;
    private int _changes;
    private int _text;

    public PhoneInput() => Forget();

    public bool IsEmpty
    {
        get
        {
            lock (_gate) return _waiting.Count == 0;
        }
    }

    public bool Add(byte id, byte[] report)
    {
        lock (_gate)
        {
            if (StepOf(id, report) is not { } step) return true;
            if (_waiting.Last?.Value.With(step) is { } sum)
            {
                _waiting.Last!.Value = sum;
                return true;
            }
            if (step.IsChange && ++_changes > MaxChanges) return false;
            Append(step);
            return true;
        }
    }

    public bool Add(string text)
    {
        lock (_gate)
        {
            if (_text + text.Length > MaxText) return false;
            _text += text.Length;
            Append(new(PhoneStepKind.Text) { Text = text });
            return true;
        }
    }

    public void AddRelease()
    {
        lock (_gate)
        {
            Forget();
            Append(new(PhoneStepKind.Release));
        }
    }

    public bool TryTake(out PhoneStep step)
    {
        lock (_gate)
        {
            step = _waiting.First?.Value ?? new(PhoneStepKind.Release);
            if (_waiting.Count == 0) return false;
            _waiting.RemoveFirst();
            if (step.IsChange) _changes--;
            if (step.Kind != PhoneStepKind.Text) return true;
            var text = step.Text;
            var length = Math.Min(TextAtOnce, text.Length);
            if (length < text.Length && char.IsHighSurrogate(text[length - 1])) length--;
            if (length < text.Length) _waiting.AddFirst(new PhoneStep(PhoneStepKind.Text) { Text = text[length..] });
            step = new(PhoneStepKind.Text) { Text = text[..length] };
            _text -= length;
            return true;
        }
    }

    public Task WaitAsync() => _ready.WaitAsync();

    public void Wake() => _ready.Release();

    private void Append(PhoneStep step)
    {
        _waiting.AddLast(step);
        _ready.Release();
    }

    private void Forget() => (_keys, _media, _buttons) = (Hid.Keyboard(Modifiers.None), Hid.Consumer(0), MouseButtons.None);

    private PhoneStep? StepOf(byte id, byte[] report)
    {
        if (id == Hid.MouseId)
        {
            var (buttons, dx, dy, wheel, pan) = Hid.ReadMouse(report);
            var isChange = buttons != _buttons;
            _buttons = buttons;
            return new(PhoneStepKind.Mouse) { Buttons = buttons, Dx = dx, Dy = dy, Wheel = wheel, Pan = pan, IsChange = isChange };
        }
        ref var last = ref id == Hid.KeyboardId ? ref _keys : ref _media;
        if (last.AsSpan().SequenceEqual(report)) return null;
        last = report;
        return new(PhoneStepKind.Report) { Id = id, Report = report, IsChange = true };
    }
}
