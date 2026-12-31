namespace LazyControl.AppTests;

public sealed class PillTextTests
{
    private readonly PillText _pill = new();

    [Fact]
    public void AReasonIsShownOnceAndThenHidden()
    {
        Assert.Equal(new PillChange(PillAction.Reason, "No device"), _pill.Next(null, "No device"));
        Assert.Null(_pill.Next(null, "No device"));
        Assert.Equal(new PillChange(PillAction.Hide), _pill.Next(null, null));
        Assert.Null(_pill.Next(null, null));
    }

    [Fact]
    public void TheEndOfControlSaysThatInputIsBack()
    {
        Assert.Equal(new PillChange(PillAction.Control, "Controlling A"), _pill.Next("Controlling A", null));
        Assert.Equal(new PillChange(PillAction.Back), _pill.Next(null, null));
        Assert.Null(_pill.Next(null, null));
    }

    [Fact]
    public void ControlGoesBeforeAReason()
    {
        _pill.Next(null, "Locked");
        Assert.Equal(new PillChange(PillAction.Control, "Controlling A"), _pill.Next("Controlling A", "Locked"));
        Assert.Equal(new PillChange(PillAction.Reason, "Locked"), _pill.Next(null, "Locked"));
        Assert.Equal(new PillChange(PillAction.Hide), _pill.Next(null, null));
    }

    [Fact]
    public void AMessageOverAReasonIsNotHiddenWithIt()
    {
        var press = new object();
        _pill.Next(null, "Locked", press);
        _pill.Cover();
        Assert.Null(_pill.Next(null, "Locked", press));
        Assert.Null(_pill.Next(null, null));
        Assert.Equal(new PillChange(PillAction.Reason, "Locked"), _pill.Next(null, "Locked", new object()));
        Assert.Equal(new PillChange(PillAction.Hide), _pill.Next(null, null));
    }

    [Fact]
    public void ASecondPressShowsTheReasonAgainOverAMessage()
    {
        _pill.Next(null, "Locked", new object());
        _pill.Cover();
        var second = new object();
        Assert.Equal(new PillChange(PillAction.Reason, "Locked"), _pill.Next(null, "Locked", second));
        Assert.Null(_pill.Next(null, "Locked", second));
        Assert.Equal(new PillChange(PillAction.Hide), _pill.Next(null, null));
    }

    [Fact]
    public void AMessageBeforeAReasonCoversNothing()
    {
        _pill.Cover();
        Assert.Equal(new PillChange(PillAction.Reason, "Locked"), _pill.Next(null, "Locked", new object()));
        Assert.Equal(new PillChange(PillAction.Hide), _pill.Next(null, null));
    }

    [Fact]
    public void ControlIsShownOverAMessage()
    {
        _pill.Next(null, "Locked", new object());
        _pill.Cover();
        Assert.Equal(new PillChange(PillAction.Control, "Controlling A"), _pill.Next("Controlling A", null));
        Assert.Equal(new PillChange(PillAction.Back), _pill.Next(null, null));
    }

    [Fact]
    public void NothingIsShownAtTheStart() => Assert.Null(_pill.Next(null, null));
}
