using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalPaceTests
{
    private readonly TerminalPace _pace = new();
    private readonly TerminalWindow _window = new();

    public static TheoryData<string> Flows => TerminalSamples.Names("terminalFlow");

    [Theory]
    [MemberData(nameof(Flows))]
    public void The_window_follows_the_samples(string name)
    {
        var inControl = false;
        foreach (var step in TerminalSamples.Find("terminalFlow", name).GetProperty("steps").EnumerateArray())
        {
            void Apply()
            {
                if (step.TryGetProperty("output", out var output)) _window.Add(output.GetInt32());
                if (step.TryGetProperty("taken", out var taken)) _window.Take(taken.GetInt32());
                if (step.TryGetProperty("control", out var control)) inControl = control.GetBoolean();
            }

            if (step.TryGetProperty("closes", out _))
            {
                Assert.Throws<InvalidDataException>(Apply);
                return;
            }
            Apply();
            Assert.Equal(step.GetProperty("waiting").GetInt32(), _window.Waiting);
            Assert.Equal(step.GetProperty("room").GetInt32(), _window.Room(inControl));
        }
    }

    [Fact]
    public void One_message_has_at_most_16384_bytes_and_no_more_than_the_window_allows()
    {
        Assert.Equal(16384, _pace.Next(_window, 0, inControl: false));
        _window.Add(262143);
        Assert.Equal(1, _pace.Next(_window, 0, inControl: false));
        Assert.Equal(0, _pace.Next(_window, 0, inControl: true));
    }

    [Theory]
    [InlineData(false, 2097152)]
    [InlineData(true, 524288)]
    public void All_terminals_together_stay_below_the_bytes_of_a_second(bool inControl, int expected)
    {
        TerminalWindow[] windows = [new(), new(), new(), new()];

        Assert.Equal(expected, SendAll(windows, 500, inControl));
        Assert.Equal(0, SendAll(windows, 1499, inControl));
        Assert.Equal(expected, SendAll(windows, 1510, inControl));
    }

    [Fact]
    public void No_second_has_too_many_bytes_wherever_it_begins()
    {
        var sent = new List<(double At, int Bytes)>();
        for (var now = 0.0; now < 5000; now += 3.7)
        {
            var bytes = Math.Min(9001, _pace.Next(_window, now, inControl: false));
            if (bytes == 0) continue;
            _pace.Sent(_window, bytes, now);
            _window.Take(bytes);
            sent.Add((now, bytes));
        }

        Assert.All(sent, first => Assert.InRange(
            sent.Where(other => other.At >= first.At && other.At < first.At + 1000).Sum(other => other.Bytes), 1, 2097152));
        Assert.InRange(sent.Sum(other => (long)other.Bytes), 9_900_000, 12_600_000);
    }

    [Fact]
    public void Sending_stops_when_control_begins_until_the_lower_rate_allows_it()
    {
        TerminalWindow[] windows = [new()];
        SendAll(windows, 0, inControl: false);

        Assert.Equal(0, _pace.Next(_window, 500, inControl: true));
        Assert.Equal(16384, _pace.Next(_window, 1010, inControl: true));
    }

    [Fact]
    public void Output_is_reported_after_32768_bytes()
    {
        var report = new TerminalReport();
        report.Add(32767, 0);
        Assert.Equal(0, report.Due(99));
        report.Add(1, 99);
        Assert.Equal(32768, report.Due(99));
        Assert.Equal(0, report.Due(1000));
    }

    [Fact]
    public void The_rest_is_reported_100_ms_after_the_last_output()
    {
        var report = new TerminalReport();
        report.Add(10, 0);
        report.Add(5, 60);
        Assert.Equal(0, report.Due(159));
        Assert.Equal(15, report.Due(160));
        Assert.Equal(0, report.Due(300));
    }

    private int SendAll(TerminalWindow[] windows, double now, bool inControl)
    {
        var total = 0;
        foreach (var _ in Enumerable.Range(0, 200))
            foreach (var window in windows)
            {
                var bytes = _pace.Next(window, now, inControl);
                if (bytes == 0) continue;
                _pace.Sent(window, bytes, now);
                window.Take(bytes);
                total += bytes;
            }
        return total;
    }
}
