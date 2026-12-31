using LazyControl.Core;

namespace LazyControl.Tests.Phones;

public sealed class PhoneInputTests
{
    private readonly PhoneInput _input = new();

    [Fact]
    public void MovementIsAddedUpButNeverAcrossAButton()
    {
        Move(0, 1, 2);
        Move(0, 3, -4, wheel: 1);
        Move(1, 5, 0);
        Move(1, 1, 1);
        Move(1, 2, 2, pan: -1);
        Move(0, 0, 0);
        Move(0, 7, 7);
        Assert.Equal(["0 4 -2 1 0", "1 5 0 0 0", "1 3 3 0 -1", "0 0 0 0 0", "0 7 7 0 0"], TakeAll());
    }

    [Fact]
    public void MovementIsNotAddedUpAcrossAKeyOrText()
    {
        Move(0, 1, 0);
        Assert.True(_input.Add(1, Hid.Keyboard(Modifiers.LeftCtrl)));
        Move(0, 1, 0);
        Assert.True(_input.Add("a"));
        Move(0, 1, 0);
        _input.AddRelease();
        Move(0, 1, 0);
        Assert.Equal(["0 1 0 0 0", "report 1 0100000000000000", "0 1 0 0 0", "text a", "0 1 0 0 0", "release", "0 1 0 0 0"], TakeAll());
    }

    [Fact]
    public void AReportThatChangesNothingTakesNoPlace()
    {
        for (var turn = 0; turn < 3000; turn++)
        {
            Assert.True(_input.Add(1, Hid.Keyboard(Modifiers.None)));
            Assert.True(_input.Add(3, Hid.Consumer(0)));
            Move(0, 1, 0);
        }
        Assert.Equal(["0 3000 0 0 0"], TakeAll());
    }

    [Fact]
    public void Exactly2000ChangesCanWait()
    {
        for (var change = 0; change < 2000; change++) Assert.True(Change(change));
        Assert.False(Change(2000));
    }

    [Fact]
    public void APlayedChangeMakesRoomAgain()
    {
        for (var change = 0; change < 2000; change++) Assert.True(Change(change));
        Assert.True(_input.TryTake(out _));
        Assert.True(Change(2000));
        Assert.False(Change(2001));
    }

    [Fact]
    public void Exactly10000UnitsOfTextCanWait()
    {
        Assert.True(_input.Add(new string('a', 5000)));
        Assert.True(_input.Add(new string('b', 5000)));
        Assert.False(_input.Add("c"));
        Assert.True(_input.TryTake(out var step));
        Assert.True(_input.Add(new string('c', step.Text.Length)));
        Assert.False(_input.Add("d"));
    }

    [Fact]
    public void LongTextComesInPartsThatKeepPairsTogether()
    {
        var text = "a" + string.Concat(Enumerable.Repeat("\U0001F44D", 300));
        Assert.True(_input.Add(text));
        var parts = new List<string>();
        while (_input.TryTake(out var step)) parts.Add(step.Text);
        Assert.Equal(text, string.Concat(parts));
        Assert.All(parts, part => Assert.InRange(part.Length, 1, 100));
        Assert.All(parts, part => Assert.False(char.IsLowSurrogate(part[0]) || char.IsHighSurrogate(part[^1])));
        Assert.True(_input.IsEmpty);
    }

    [Fact]
    public void AfterAReleaseTheSameKeyIsAChangeAgain()
    {
        var key = Hid.Keyboard(Modifiers.None, 0x04);
        _input.Add(1, key);
        _input.AddRelease();
        _input.Add(1, key);
        Assert.Equal(["report 1 0000040000000000", "release", "report 1 0000040000000000"], TakeAll());
    }

    [Fact]
    public void AStepDoesNotShowWhatItHolds()
    {
        _input.Add("secret");
        _input.TryTake(out var step);
        Assert.DoesNotContain("secret", step.ToString());
        Assert.DoesNotContain("secret", _input.ToString());
        Assert.Equal("Write", new PcMessage(PcMessageType.Write, "secret"u8.ToArray()).ToString());
    }

    [Fact]
    public async Task WaitingEndsWithTheNextInput()
    {
        var waiting = _input.WaitAsync();
        Assert.False(waiting.IsCompleted);
        _input.Add("a");
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private bool Change(int number) => _input.Add(1, Hid.Keyboard(number % 2 == 0 ? Modifiers.LeftCtrl : Modifiers.None));

    private void Move(byte buttons, int dx, int dy, int wheel = 0, int pan = 0) =>
        Assert.True(_input.Add(2, Hid.Mouse((MouseButtons)buttons, dx, dy, wheel, pan)));

    private List<string> TakeAll()
    {
        var steps = new List<string>();
        while (_input.TryTake(out var step))
            steps.Add(step.Kind switch
            {
                PhoneStepKind.Mouse => $"{(int)step.Buttons} {step.Dx} {step.Dy} {step.Wheel} {step.Pan}",
                PhoneStepKind.Report => $"report {step.Id} {Convert.ToHexStringLower(step.Report)}",
                PhoneStepKind.Text => $"text {step.Text}",
                _ => "release"
            });
        return steps;
    }
}
