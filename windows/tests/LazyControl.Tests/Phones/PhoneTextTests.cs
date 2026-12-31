using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Phones;

public sealed class PhoneTextTests
{
    [Theory]
    [InlineData("a\r\nb\rc\nd", "a\nb\nc\nd")]
    [InlineData("a\tb\u001b\u0000\u0085\u007fc", "a\tbc")]
    [InlineData("Chào 👋\u2028x", "Chào 👋\u2028x")]
    [InlineData("\u0000\u0007", "")]
    [InlineData("\r\r\n", "\n\n")]
    public void CleansTheText(string text, string expected)
    {
        Assert.Equal(expected, PhoneText.Clean(text, out var isCut));
        Assert.False(isCut);
    }

    [Fact]
    public void CutsAfterCleaningWithoutSplittingACharacter()
    {
        Assert.Equal(5000, PhoneText.Clean(new string('a', 5000) + "\r\0", out var isCut).Length);
        Assert.True(isCut);
        Assert.Equal(new string('a', 5000), PhoneText.Clean("\0" + new string('a', 5000), out isCut));
        Assert.False(isCut);
        Assert.Equal(new string('a', 4999), PhoneText.Clean(new string('a', 4999) + "👋", out isCut));
        Assert.True(isCut);
    }

    [Fact]
    public void TheLargestTextFitsInAMessage()
    {
        var content = Encoding.UTF8.GetBytes(PhoneText.Clean(new string('ế', 6000), out _));
        Assert.Equal(15000, content.Length);
        Assert.Equal(15005, PcMessage.Pack(PcMessageType.Write, content).Length);
        Assert.Throws<InvalidDataException>(() => PcMessage.Pack(PcMessageType.Write, new byte[15001]));
        Assert.Throws<InvalidDataException>(() => PcMessage.Pack(PcMessageType.Write, []));
    }

    [Fact]
    public void HalfACharacterOfTheClipboardStillFitsTheContract()
    {
        var content = Encoding.UTF8.GetBytes(PhoneText.Clean(new string('\ude00', 5001), out _));
        Assert.Equal(15000, content.Length);
        Assert.Equal(new string('\ufffd', 5000), PhoneText.Read(content));
    }

    [Theory]
    [InlineData(new byte[] { 0x73, 0xC3, 0x28 })]
    [InlineData(new byte[] { 0x73, 0x1B })]
    public void AWrongTextIsNotPartOfTheError(byte[] content)
    {
        var error = Assert.Throws<InvalidDataException>(() => PhoneText.Read(content));
        Assert.Equal("The text to write is not valid.", error.Message);
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData("ready", true, PhoneState.Ready, true)]
    [InlineData("ready", false, PhoneState.Ready, false)]
    [InlineData("locked", true, PhoneState.Locked, false)]
    [InlineData("off", true, PhoneState.Off, false)]
    [InlineData("resting", true, PhoneState.Off, false)]
    [InlineData("Ready", true, PhoneState.Off, false)]
    public void KnowsTheState(string state, bool typing, PhoneState expected, bool canType)
    {
        var json = "{\"state\":\"" + state + "\",\"typing\":" + (typing ? "true" : "false") + "}";
        var read = new PcMessage(PcMessageType.ControlState, Encoding.UTF8.GetBytes(json)).AsControlState;
        Assert.Equal(expected, read.Known);
        Assert.Equal(canType, read.CanType);
    }

    [Theory]
    [InlineData("""{"state":null,"typing":true}""")]
    [InlineData("""{"state":"ready","typing":null}""")]
    [InlineData("""{"state":"ready","typing":1}""")]
    [InlineData("""{"state":"\ud800","typing":true}""")]
    [InlineData("null")]
    [InlineData("[]")]
    public void RejectsAWrongState(string json) =>
        Assert.Throws<InvalidDataException>(() => new PcMessage(PcMessageType.ControlState, Encoding.UTF8.GetBytes(json)).AsControlState);
}
