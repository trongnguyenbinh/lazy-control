using LazyControl.Core;

namespace LazyControl.AppTests;

public sealed class HeaderStatusTests
{
    private static readonly StatusMessage ControlOff = new(MessageId.PhoneControlOff, "Tab");
    private bool _linkIsOn = true;
    private readonly HeaderStatus _status;

    public HeaderStatusTests() => _status = new(() => _linkIsOn);

    [Fact]
    public void AnEndedNoticeGivesWayToReady()
    {
        _status.Settle(new(MessageId.Ready));
        _status.Show(ControlOff);
        Assert.True(_status.End(new(MessageId.PhoneControlOff, "Tab")));
        Assert.Equal(new(MessageId.Ready), _status.Shown);
    }

    [Theory]
    [InlineData(MessageId.PhoneTakenBack, "Tab")]
    [InlineData(MessageId.PhoneControlOff, "Other")]
    [InlineData(MessageId.FilesNotSent, "")]
    public void ANewerMessageStays(MessageId id, string detail)
    {
        _status.Settle(new(MessageId.Ready));
        _status.Show(ControlOff);
        _status.Show(new(id, detail));
        Assert.False(_status.End(ControlOff));
        Assert.Equal(new(id, detail), _status.Shown);
    }

    [Theory]
    [InlineData(true, MessageId.ReadyForPcs)]
    [InlineData(false, MessageId.NoBluetooth)]
    public void WithoutBluetoothTheLinkDecides(bool linkIsOn, MessageId normal)
    {
        _status.Settle(new(MessageId.NoBluetooth), isWithoutBluetooth: true);
        _linkIsOn = linkIsOn;
        _status.Show(ControlOff);
        Assert.True(_status.End(ControlOff));
        Assert.Equal(new(normal), _status.Shown);
    }

    [Fact]
    public void AFailedStartIsNotCalledReady()
    {
        _status.Settle(new(MessageId.StartFailed, "reason"));
        _status.Show(ControlOff);
        Assert.True(_status.End(ControlOff));
        Assert.Equal(new(MessageId.StartFailed, "reason"), _status.Shown);
    }

    [Fact]
    public void SettlingKeepsTheShownMessage()
    {
        _status.Show(ControlOff);
        _status.Settle(new(MessageId.Ready));
        Assert.Equal(ControlOff, _status.Shown);
    }

    [Theory]
    [InlineData(MessageId.PasteEmpty)]
    [InlineData(MessageId.PasteFailed)]
    [InlineData(MessageId.PasteCut)]
    [InlineData(MessageId.PasteSkipped)]
    [InlineData(MessageId.PasteCutAndSkipped)]
    [InlineData(MessageId.PhoneMouseOnly)]
    [InlineData(MessageId.NotWhileControlled)]
    public void AnAnswerToPastingIsShownDuringControl(MessageId id)
    {
        var notice = new StatusMessage(id, "5");
        Assert.True(_status.Pass(notice));
        Assert.Equal(notice, _status.Passing);
        Assert.True(_status.EndPassing(notice));
        Assert.Null(_status.Passing);
    }

    [Theory]
    [InlineData(MessageId.FilesNotSent)]
    [InlineData(MessageId.PhoneTakenBack)]
    public void OtherMessagesWaitUntilControlEnds(MessageId id)
    {
        Assert.False(_status.Pass(new(id)));
        Assert.Null(_status.Passing);
    }

    [Fact]
    public void ARepeatedAnswerIsShownForItsWholeTime()
    {
        var first = new StatusMessage(MessageId.PasteEmpty);
        var second = new StatusMessage(MessageId.PasteEmpty);
        _status.Pass(first);
        _status.Pass(second);
        Assert.False(_status.EndPassing(first));
        Assert.NotNull(_status.Passing);
        Assert.True(_status.EndPassing(second));
    }

    [Fact]
    public void AnAnswerDoesNotOutliveControl()
    {
        var notice = new StatusMessage(MessageId.PasteEmpty);
        _status.TargetIs("A");
        _status.Pass(notice);
        _status.TargetIs(null);
        Assert.Null(_status.Passing);
        Assert.False(_status.EndPassing(notice));
    }

    [Fact]
    public void AnAnswerStaysWithItsDevice()
    {
        var notice = new StatusMessage(MessageId.PasteEmpty);
        _status.TargetIs("A");
        _status.Pass(notice);
        _status.TargetIs("A");
        Assert.Equal(notice, _status.Passing);
        _status.TargetIs("B");
        Assert.Null(_status.Passing);
    }

    [Fact]
    public void AReasonForNotEnteringPassesOnThePc()
    {
        _status.Refuse(ControlOff);
        Assert.Equal(ControlOff, _status.Refused);
        Assert.Null(_status.Passing);
        Assert.True(_status.EndPassing(ControlOff));
        Assert.Null(_status.Refused);
    }

    [Fact]
    public void AReasonForNotEnteringEndsWhenADeviceIsEntered()
    {
        _status.Refuse(ControlOff);
        _status.TargetIs("A");
        Assert.Null(_status.Refused);
        _status.Refuse(ControlOff);
        Assert.Null(_status.Refused);
    }

    [Fact]
    public void AReasonThatNoLongerHoldsEnds()
    {
        _status.Settle(new(MessageId.Ready));
        _status.Show(ControlOff);
        _status.Refuse(ControlOff);
        Assert.True(_status.End(new(MessageId.PhoneControlOff, "Tab")));
        Assert.Null(_status.Refused);
    }

    [Fact]
    public void AReasonEndsAlsoWhenTheHeaderShowsSomethingNewer()
    {
        _status.Refuse(ControlOff);
        _status.Show(new(MessageId.FilesNotSent));
        Assert.True(_status.End(ControlOff));
        Assert.Null(_status.Refused);
        Assert.Equal(new(MessageId.FilesNotSent), _status.Shown);
    }

    [Fact]
    public void TheSecondPressKeepsTheReasonForItsWholeTime()
    {
        var second = new StatusMessage(MessageId.PhoneControlOff, "Tab");
        _status.Refuse(ControlOff);
        _status.Refuse(second);
        Assert.False(_status.EndPassing(ControlOff));
        Assert.NotNull(_status.Refused);
        Assert.True(_status.EndPassing(second));
    }
}
