using LazyControl.Core;

namespace LazyControl;

public sealed class MouseCenter
{
    private const string KeyValue = "CrossingKey";
    private const string FindValue = "FindPointer";
    private const string PointerLock = "pointerLock";
    private const string CrossingKeyAction = "crossingKey";
    private const string FindPointer = "findPointer";
    private readonly AppInstance _instance;
    private readonly SwitchController _controller;
    private readonly ShakeDetector _shake = new();
    private volatile bool _findsPointer;

    public MouseCenter(AppInstance instance, SwitchController controller)
    {
        _instance = instance;
        _controller = controller;
        _findsPointer = instance.ReadSwitch(FindValue);
        controller.CrossingKey = KeyFrom(instance.ReadText(KeyValue));
    }

    public bool FindsPointer => _findsPointer;

    public event Action? Changed;
    public event Action? Shaken;

    public bool Apply(UiCommand command)
    {
        switch (command)
        {
            case { Action: PointerLock, Enabled: { } isLocked }:
                _controller.SetLocked(isLocked);
                break;
            case { Action: CrossingKeyAction, Key: { } key } when Enum.IsDefined(key):
                _instance.Write(KeyValue, key.ToString());
                _controller.CrossingKey = key;
                break;
            case { Action: FindPointer, Enabled: { } finds }:
                _instance.Write(FindValue, finds ? 1 : 0);
                _findsPointer = finds;
                break;
            default:
                return false;
        }
        Changed?.Invoke();
        return true;
    }

    public void Moved(int x, int y)
    {
        if (_findsPointer && _shake.Feed(x, y, _controller.Router.Dragging, Environment.TickCount64)) Shaken?.Invoke();
    }

    private static CrossingKey KeyFrom(string? saved) =>
        Array.Find(Enum.GetValues<CrossingKey>(), key => key.ToString() == saved);
}
