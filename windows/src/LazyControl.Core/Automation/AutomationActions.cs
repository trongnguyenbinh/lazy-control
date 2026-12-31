namespace LazyControl.Core;

public sealed class AutomationActions(IPcMachine machine, Action endControl, Action<string, string> show)
{
    private readonly object _gate = new();
    private Task _last = Task.CompletedTask;

    public void Start(AutomationRule rule, string name)
    {
        lock (_gate) _last = _last.ContinueWith(_ => CarryOut(rule, name), TaskScheduler.Default);
    }

    public Task Settled()
    {
        lock (_gate) return _last;
    }

    private void CarryOut(AutomationRule rule, string name)
    {
        try
        {
            switch (rule.Do)
            {
                case AutomationAction.Lock:
                    Lock();
                    break;
                case AutomationAction.Mute:
                    machine.SetMuted(true);
                    break;
                case AutomationAction.Unmute:
                    machine.SetMuted(false);
                    break;
                case AutomationAction.Show:
                    show($"auto.said.{rule.When}", name);
                    break;
            }
        }
        catch (Exception)
        {
            show("auto.failed", name);
        }
    }

    private void Lock()
    {
        try
        {
            endControl();
        }
        finally
        {
            machine.Lock();
        }
    }
}
