using LazyControl.Core;

namespace LazyControl.Tests.Network;

public sealed class CableWatchTests
{
    private static readonly NetworkAdapter Blocked = new([@"USB\Class_E0&SubClass_01&Prot_03"], 22);
    private static readonly NetworkAdapter Working = new([@"USB\Class_E0&SubClass_01&Prot_03"], 0);
    private static readonly NetworkAdapter Other = new([@"PCI\VEN_1234&DEV_5678"], 22);
    private IReadOnlyList<NetworkAdapter>? _adapters = [];
    private int _changes;

    [Fact]
    public void TellsOnceWhenTheAdapterIsDisabledAndOnceWhenItIsNot()
    {
        var watch = Watch();
        _adapters = [Other, Blocked];
        watch.Check();
        watch.Check();
        Assert.True(watch.IsDisabled);
        Assert.Equal(1, _changes);
        _adapters = [Other, Working];
        watch.Check();
        watch.Check();
        Assert.False(watch.IsDisabled);
        Assert.Equal(2, _changes);
    }

    [Fact]
    public void AnUnpluggedAdapterIsForgotten()
    {
        var watch = Watch();
        _adapters = [Blocked];
        watch.Check();
        _adapters = [];
        watch.Check();
        Assert.False(watch.IsDisabled);
    }

    [Fact]
    public void SaysNothingWithoutADisabledCable()
    {
        var watch = Watch();
        _adapters = [Working, Other];
        watch.Check();
        Assert.False(watch.IsDisabled);
        Assert.Equal(0, _changes);
    }

    [Fact]
    public void AFailedQueryKeepsWhatWasKnown()
    {
        var watch = Watch();
        _adapters = [Blocked];
        watch.Check();
        _adapters = null;
        watch.Check();
        Assert.True(watch.IsDisabled);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public void ACheckDuringAnotherOneIsLeftOut()
    {
        CableWatch? watch = null;
        var reads = 0;
        watch = new(() =>
        {
            if (++reads == 1) watch!.Check();
            return [Blocked];
        });
        watch.Check();
        Assert.Equal(1, reads);
        watch.Check();
        Assert.Equal(2, reads);
    }

    private CableWatch Watch()
    {
        var watch = new CableWatch(() => _adapters);
        watch.Changed += () => _changes++;
        return watch;
    }
}
