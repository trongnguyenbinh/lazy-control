using LazyControl.Core;

namespace LazyControl;

public sealed record UiMouse(bool Locked, CrossingKey CrossingKey, bool FindsPointer)
{
    public static UiMouse From(AppHost host) => new(host.Controller.Locked, host.Controller.CrossingKey, host.Mouse.FindsPointer);
}
