using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalLockTests
{
    public static TheoryData<string> Locks => TerminalSamples.Names("terminalLock");

    [Theory]
    [MemberData(nameof(Locks))]
    public async Task A_size_has_the_effect_of_the_samples(string name)
    {
        var sample = TerminalSamples.Find("terminalLock", name);
        var locks = new TerminalLock(isLocked: false);
        for (var count = 0; count < sample.GetProperty("locks").GetInt32(); count++)
        {
            locks.Set(false);
            locks.Set(true);
        }
        locks.Set(sample.GetProperty("locked").GetBoolean());
        var size = (await TerminalSamples.ReadAsync(sample.GetProperty("size"))).AsTerminalSize;

        Assert.Equal(sample.GetProperty("locks").GetInt32(), locks.Count);
        if (sample.GetProperty("effect").GetString() == "closes") Assert.Throws<InvalidDataException>(() => locks.Counts(size));
        else Assert.Equal(sample.GetProperty("effect").GetString() == "counts", locks.Counts(size));
    }

    [Fact]
    public void A_session_that_begins_during_a_lock_begins_with_0()
    {
        var locks = new TerminalLock(isLocked: true);

        Assert.False(locks.Set(true));
        Assert.Equal((0, true), (locks.Count, locks.IsLocked));
        Assert.True(locks.Set(false));
        Assert.True(locks.Set(true));
        Assert.Equal(1, locks.Count);
    }
}
