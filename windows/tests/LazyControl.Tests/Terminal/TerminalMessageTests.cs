using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalMessageTests
{
    public static TheoryData<string> Messages => TerminalSamples.Names("terminalMessages");
    public static TheoryData<string> Invalid => TerminalSamples.Names("terminalInvalid");
    public static TheoryData<string> Pastes => TerminalSamples.Names("terminalPaste");

    [Theory]
    [MemberData(nameof(Messages))]
    public async Task Each_sample_is_read(string name)
    {
        var sample = TerminalSamples.Find("terminalMessages", name);
        var message = await TerminalSamples.ReadAsync(name);

        Assert.Equal(sample.GetProperty("type").GetInt32(), (int)message.Type);
        Assert.Equal(sample.GetProperty("content").GetString(), Convert.ToHexStringLower(message.Content));
        Assert.Equal(sample.GetProperty("message").GetString(), Convert.ToHexStringLower(PcMessage.Pack(message.Type, message.Content)));
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    public Task Each_invalid_sample_is_refused(string name) => Assert.ThrowsAsync<InvalidDataException>(() =>
        TerminalSamples.ReadAsync(TerminalSamples.Find("terminalInvalid", name).GetProperty("message")));

    [Theory]
    [MemberData(nameof(Pastes))]
    public void A_text_is_divided_as_in_the_samples(string name)
    {
        var sample = TerminalSamples.Find("terminalPaste", name);
        var messages = TerminalMessage.Divide(sample.GetProperty("terminal").GetInt32(), sample.GetProperty("text").GetString()!)
            .Select(content => Convert.ToHexStringLower(PcMessage.Pack(PcMessageType.TerminalInput, content)));

        Assert.Equal(sample.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), messages);
    }

    [Theory]
    [InlineData("terminalState off", TerminalState.Off, 0)]
    [InlineData("terminalState locked", TerminalState.Locked, 1)]
    [InlineData("terminalState prevented", TerminalState.Prevented, 0)]
    [InlineData("terminalState locked with shells that are not read", TerminalState.Locked, 3)]
    [InlineData("terminalState with an unknown state, counts as off", TerminalState.Off, 0)]
    public async Task The_state_arrives(string name, TerminalState state, int locks)
    {
        var offer = (await TerminalSamples.ReadAsync(name)).AsTerminalState;

        Assert.Equal((state, locks), (offer.State, offer.Locks));
        Assert.Empty(offer.Shells);
    }

    [Fact]
    public async Task Only_known_shells_arrive_and_each_one_once()
    {
        Assert.Equal([ShellKind.PowerShell, ShellKind.Pwsh, ShellKind.Cmd], (await TerminalSamples.ReadAsync("terminalState ready")).AsTerminalState.Shells);
        Assert.Equal([ShellKind.PowerShell], (await TerminalSamples.ReadAsync("terminalState ready with a shell that is not known")).AsTerminalState.Shells);
        Assert.Equal([ShellKind.Cmd, ShellKind.Pwsh],
            TerminalMessage.ReadState("""{"state":"ready","locks":0,"shells":["cmd","pwsh","cmd"]}"""u8.ToArray()).Shells);
    }

    [Fact]
    public async Task A_request_arrives()
    {
        Assert.Equal(new TerminalRequest(1, ShellKind.PowerShell), (await TerminalSamples.ReadAsync("terminalOpen")).AsTerminalOpen);
        Assert.Equal(new TerminalRequest(2147483647, null),
            (await TerminalSamples.ReadAsync("terminalOpen with the highest number and a shell of 16 characters")).AsTerminalOpen);
    }

    [Theory]
    [InlineData("terminalReply accepted", null)]
    [InlineData("terminalReply refused, notAllowed", TerminalRefusal.NotAllowed)]
    [InlineData("terminalReply refused, locked", TerminalRefusal.Locked)]
    [InlineData("terminalReply refused, busy", TerminalRefusal.Busy)]
    [InlineData("terminalReply refused, unavailable", TerminalRefusal.Unavailable)]
    [InlineData("terminalReply refused, noRecord", TerminalRefusal.NoRecord)]
    [InlineData("terminalReply refused with an unknown reason, counts as unavailable", TerminalRefusal.Unavailable)]
    [InlineData("terminalReply refused without a reason, counts as unavailable", TerminalRefusal.Unavailable)]
    [InlineData("terminalReply with an unknown result, counts as refused", TerminalRefusal.Unavailable)]
    public async Task A_reply_arrives(string name, TerminalRefusal? refusal) =>
        Assert.Equal(new TerminalReply(1, refusal), (await TerminalSamples.ReadAsync(name)).AsTerminalReply);

    [Fact]
    public void A_refusal_with_a_number_as_reason_counts_as_unavailable() => Assert.Equal(new TerminalReply(1, TerminalRefusal.Unavailable),
        TerminalMessage.ReadReply("""{"terminal":1,"result":"refused","reason":4}"""u8.ToArray()));

    [Theory]
    [InlineData(PcMessageType.TerminalState, """{"\ud800":"shells"}""")]
    [InlineData(PcMessageType.TerminalState, """{"state":"off","\udc00":1}""")]
    [InlineData(PcMessageType.TerminalState, """{"\udc00":1,"state":"off"}""")]
    [InlineData(PcMessageType.TerminalState, """{"state":"\ud800"}""")]
    [InlineData(PcMessageType.TerminalOpen, """{"terminal":1,"shell":"cmd","\ud800":1}""")]
    [InlineData(PcMessageType.TerminalReply, """{"terminal":1,"result":"refused","\ud800":1}""")]
    public void Half_of_a_surrogate_pair_in_json_is_refused(PcMessageType type, string json) =>
        Assert.Throws<InvalidDataException>(() => TerminalMessage.Read(type, Encoding.UTF8.GetBytes(json)));

    [Fact]
    public async Task Binary_messages_arrive()
    {
        var input = (await TerminalSamples.ReadAsync("terminalInput Vietnamese")).AsTerminalInput;
        Assert.Equal((1, "echo Tiếng Việt\r"), (input.Terminal, Encoding.UTF8.GetString(input.Bytes)));
        Assert.Equal([0xff, 0xfe], (await TerminalSamples.ReadAsync("terminalOutput that is not UTF-8")).AsTerminalOutput.Bytes);
        Assert.Equal(new TerminalTaken(2147483647, 262144), (await TerminalSamples.ReadAsync("terminalTaken 262144 bytes")).AsTerminalTaken);
        Assert.Equal(new TerminalSize(1, 120, 30, 1), (await TerminalSamples.ReadAsync("terminalSize after the first lock")).AsTerminalSize);
        Assert.Equal(new TerminalSize(2147483647, 500, 200, 0), (await TerminalSamples.ReadAsync("terminalSize 500 by 200, the largest")).AsTerminalSize);
        Assert.Equal(2147483647, (await TerminalSamples.ReadAsync("terminalClose with the highest number")).AsTerminalClose);
    }

    [Theory]
    [InlineData("terminalEnded, the shell ended", TerminalEnd.ShellEnded, 0u)]
    [InlineData("terminalEnded, the shell ended with 1", TerminalEnd.ShellEnded, 1u)]
    [InlineData("terminalEnded, closed by the viewer", TerminalEnd.ClosedByViewer, 0u)]
    [InlineData("terminalEnded at the host", TerminalEnd.EndedByHost, 0u)]
    [InlineData("terminalEnded, not started", TerminalEnd.NotStarted, 0u)]
    [InlineData("terminalEnded, too much input", TerminalEnd.TooMuchInput, 0u)]
    [InlineData("terminalEnded with reason 6, counts as 3", TerminalEnd.EndedByHost, 0u)]
    [InlineData("terminalEnded with reason 0, counts as 3", TerminalEnd.EndedByHost, 0u)]
    [InlineData("terminalEnded with reason 2 and an exit code that is not read", TerminalEnd.ClosedByViewer, 0u)]
    public async Task An_end_arrives(string name, TerminalEnd reason, uint exitCode) =>
        Assert.Equal(new TerminalEnding(1, reason, exitCode), (await TerminalSamples.ReadAsync(name)).AsTerminalEnded);

    [Fact]
    public void Written_messages_match_the_samples()
    {
        Assert.Equal(TerminalSamples.Content("terminalState off"), TerminalMessage.Write(new TerminalOffer(TerminalState.Off)));
        Assert.Equal(TerminalSamples.Content("terminalState prevented"), TerminalMessage.Write(new TerminalOffer(TerminalState.Prevented, 2, [ShellKind.Cmd])));
        Assert.Equal(TerminalSamples.Content("terminalState locked"), TerminalMessage.Write(new TerminalOffer(TerminalState.Locked, 1, [ShellKind.Cmd])));
        Assert.Equal(TerminalSamples.Content("terminalState ready"),
            TerminalMessage.Write(new TerminalOffer(TerminalState.Ready, 0, [ShellKind.PowerShell, ShellKind.Pwsh, ShellKind.Cmd])));
        Assert.Equal(TerminalSamples.Content("terminalOpen"), TerminalMessage.WriteOpen(1, ShellKind.PowerShell));
        Assert.Equal(TerminalSamples.Content("terminalReply accepted"), TerminalMessage.Write(new TerminalReply(1, null)));
        Assert.Equal(TerminalSamples.Content("terminalReply refused, noRecord"), TerminalMessage.Write(new TerminalReply(1, TerminalRefusal.NoRecord)));
        Assert.Equal(TerminalSamples.Content("terminalOutput that is not UTF-8"), TerminalMessage.Write(new TerminalBytes(1, [0xff, 0xfe])));
        Assert.Equal(TerminalSamples.Content("terminalTaken 262144 bytes"), TerminalMessage.Write(new TerminalTaken(2147483647, 262144)));
        Assert.Equal(TerminalSamples.Content("terminalSize after the first lock"), TerminalMessage.Write(new TerminalSize(1, 120, 30, 1)));
        Assert.Equal(TerminalSamples.Content("terminalClose with the highest number"), TerminalMessage.WriteClose(2147483647));
        Assert.Equal(TerminalSamples.Content("terminalEnded, the shell ended with the highest exit code"),
            TerminalMessage.Write(new TerminalEnding(2147483647, TerminalEnd.ShellEnded, 4294967295)));
        Assert.Equal(TerminalSamples.Content("terminalEnded, closed by the viewer"),
            TerminalMessage.Write(new TerminalEnding(1, TerminalEnd.ClosedByViewer, 7)));
    }

    [Fact]
    public void Half_of_a_surrogate_pair_is_sent_as_the_replacement_character() =>
        Assert.Equal([1, 0, 0, 0, 0x61, 0xef, 0xbf, 0xbd], TerminalMessage.Divide(1, "a\ud800").Single());

    [Fact]
    public void An_empty_text_becomes_no_message() => Assert.Empty(TerminalMessage.Divide(1, ""));

    [Fact]
    public void Text_and_shells_are_not_in_the_text_of_the_values()
    {
        Assert.Equal("1", new TerminalBytes(1, "secret"u8.ToArray()).ToString());
        Assert.Equal("1", new TerminalRequest(1, ShellKind.Cmd).ToString());
        Assert.Equal("Ready, 2", new TerminalOffer(TerminalState.Ready, 2, [ShellKind.Cmd]).ToString());
    }

    [Theory]
    [InlineData("terminalState off")]
    [InlineData("terminalInput Ctrl+C")]
    [InlineData("terminalEnded, not started")]
    public async Task The_messages_are_only_for_pcs(string name) => Assert.True((await TerminalSamples.ReadAsync(name)).IsOnlyForPcs);
}
