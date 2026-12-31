using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

internal static class RecordCalls
{
    public static long? Begin(this TerminalRecord record, string device, string name)
    {
        var start = record.Begin(device, name, _ => null);
        Assert.True(start.Refusal is null or TerminalRefusal.NoRecord);
        return start.Refusal is null ? start.Number : null;
    }

    public static TerminalLoad LoadOf(this TerminalRecord record, string device, string name)
    {
        TerminalLoad found = default;
        record.Begin(device, name, load =>
        {
            found = load;
            return TerminalRefusal.Busy;
        });
        return found;
    }
}
