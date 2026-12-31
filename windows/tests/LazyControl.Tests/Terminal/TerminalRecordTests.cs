using System.Text;
using System.Text.Json;
using LazyControl.Core;
using LazyControl.Tests.Manage;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalRecordTests : IDisposable
{
    private const string Desk = "pc:desk";
    private const string Lap = "pc:lap";
    private readonly TestFolder _folder = new();
    private readonly ManualClock _clock = new();
    private readonly string _path;
    private readonly TerminalRecord _record;

    public TerminalRecordTests()
    {
        _path = Path.Combine(_folder.Path, "terminal-record.json");
        _record = Open();
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void The_beginning_is_in_the_file_before_the_end()
    {
        var number = _record.Begin(Desk, "DESK")!.Value;
        var begun = Assert.Single(Open().Entries);
        Assert.Equal((TerminalRecordKind.Terminal, "DESK", null, false), (begun.Kind, begun.Name, begun.End, begun.IsOpen));
        Assert.True(_record.Entries[0].IsOpen);
        Assert.False(_record.Entries[0].HasLostEnd);

        _clock.Advance(90);
        _record.End(number);
        var ended = Assert.Single(Open().Entries);
        Assert.Equal((DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch.AddSeconds(90)), (ended.Time, ended.End));
        Assert.False(ended.HasLostEnd);
    }

    [Fact]
    public void The_file_has_only_what_the_design_lists()
    {
        _record.End(_record.Begin(Desk, "DESK")!.Value);
        _record.Refused(Lap, "LAP");
        _record.Add(TerminalRecordKind.Stopped, Desk, "DESK");
        _record.Clear();
        _record.End(_record.Begin(Desk, "DESK")!.Value);
        _record.Refused(Lap, "LAP");
        _record.Add(TerminalRecordKind.PermissionGiven, Desk, "DESK");
        var text = File.ReadAllText(_path);

        Assert.DoesNotContain("pc:", text);
        Assert.Equal(["cleared: kind,time", "terminal: kind,name,time,end", "refused: kind,name,time,last,times", "permissionGiven: kind,name,time"],
            JsonDocument.Parse(text).RootElement.EnumerateArray().Select(entry =>
                $"{entry.GetProperty("kind")}: {string.Join(',', entry.EnumerateObject().Select(field => field.Name))}"));
    }

    [Fact]
    public void An_end_that_is_missing_after_a_restart_is_not_guessed()
    {
        _record.Begin(Desk, "DESK");
        _clock.Advance(1000);

        Assert.True(Open().Entries[0].HasLostEnd);
    }

    [Fact]
    public void Terminals_are_never_joined()
    {
        for (var count = 0; count < 3; count++) _record.End(_record.Begin(Desk, "DESK")!.Value);

        Assert.Equal(3, Open().Entries.Count);
    }

    [Fact]
    public void Nothing_begins_when_the_file_cannot_be_written()
    {
        _record.Add(TerminalRecordKind.PermissionGiven, Desk, "DESK");
        using (Blocked())
        {
            Assert.Null(_record.Begin(Desk, "DESK"));
            Assert.False(_record.Add(TerminalRecordKind.PermissionGiven, Lap, "LAP"));
            Assert.False(_record.Add(TerminalRecordKind.AllowedAgain, Lap, "LAP"));
            Assert.False(_record.Clear());
            Assert.Single(_record.Entries);
            Assert.True(_record.IsUnwritable);
        }
        Assert.NotNull(_record.Begin(Desk, "DESK"));
        Assert.False(_record.IsUnwritable);
    }

    [Theory]
    [InlineData(TerminalRecordKind.Stopped)]
    [InlineData(TerminalRecordKind.PermissionRemoved)]
    public void What_takes_effect_at_once_is_written_later_when_the_file_was_blocked(TerminalRecordKind kind)
    {
        using (Blocked()) Assert.False(_record.Add(kind, Desk, "DESK"));
        Assert.Equal(kind, Assert.Single(_record.Entries).Kind);

        _record.Save();
        Assert.Equal(kind, Assert.Single(Open().Entries).Kind);
    }

    [Fact]
    public void An_end_that_cannot_be_written_is_shown_as_not_recorded()
    {
        var number = _record.Begin(Desk, "DESK")!.Value;
        using (Blocked()) _record.End(number);

        Assert.True(_record.Entries[0].HasLostEnd);
        Assert.Equal(0, _record.LoadOf(Desk, "DESK").Open);
    }

    [Fact]
    public void Refused_requests_of_one_pc_within_an_hour_are_one_entry()
    {
        _record.Refused(Desk, "DESK");
        _clock.Advance(1800);
        _record.Refused(Lap, "LAP");
        _record.Refused(Desk, "DESK");
        _clock.Advance(1799);
        _record.Refused(Desk, "DESK");
        _clock.Advance(1);
        _record.Refused(Desk, "DESK");

        Assert.Equal([("DESK", 0, 3599, 3), ("LAP", 1800, 1800, 1), ("DESK", 3600, 3600, 1)],
            Open().Entries.Select(entry => (entry.Name!, Seconds(entry.Time), Seconds(entry.Last!.Value), entry.Times!.Value)));
    }

    [Fact]
    public void A_flood_of_refused_requests_writes_the_file_every_10_s_at_most()
    {
        _record.Refused(Desk, "DESK");
        for (var count = 0; count < 50; count++) _record.Refused(Desk, "DESK");
        Assert.Equal(1, Open().Entries[0].Times);
        Assert.Equal(51, _record.Entries[0].Times);

        _clock.Advance(10);
        _record.Refused(Desk, "DESK");
        Assert.Equal(52, Open().Entries[0].Times);
        _record.Refused(Desk, "DESK");
        _record.Save();
        Assert.Equal(53, Open().Entries[0].Times);
    }

    [Fact]
    public void The_load_counts_open_terminals_of_all_and_new_ones_of_one_pc()
    {
        _record.Begin(Desk, "DESK");
        _record.End(_record.Begin(Desk, "DESK")!.Value);
        _record.Begin(Lap, "LAP");
        Assert.Equal(new TerminalLoad(2, 2, 2), _record.LoadOf(Desk, "DESK"));

        _clock.Advance(10);
        Assert.Equal(new TerminalLoad(2, 0, 2), _record.LoadOf(Desk, "DESK"));
        _clock.Advance(3590);
        Assert.Equal(new TerminalLoad(2, 0, 0), _record.LoadOf(Desk, "DESK"));
    }

    [Fact]
    public void A_refused_terminal_leaves_no_entry()
    {
        Assert.Equal(new TerminalStart(0, TerminalRefusal.Locked), _record.Begin(Desk, "DESK", _ => TerminalRefusal.Locked));
        Assert.Empty(_record.Entries);
    }

    [Fact]
    public void Sessions_that_ask_at_the_same_time_get_4_terminals_together()
    {
        var starts = new TerminalStart[12];
        Parallel.For(0, starts.Length, new ParallelOptions { MaxDegreeOfParallelism = 12 }, index =>
            starts[index] = _record.Begin($"pc:{index}", $"PC {index}", load => load.IsFull ? TerminalRefusal.Busy : null));

        Assert.Equal(4, starts.Count(start => start.Refusal is null));
        Assert.Equal(8, starts.Count(start => start.Refusal == TerminalRefusal.Busy));
        Assert.Equal(4, _record.Entries.Count);
    }

    [Fact]
    public void A_restart_does_not_set_the_count_of_the_hour_back()
    {
        for (var count = 0; count < 5; count++) _record.End(_record.Begin(Desk, "DESK")!.Value);
        var next = Open();

        Assert.Equal(new TerminalLoad(0, 5, 5), next.LoadOf(Desk, "DESK"));
        next.Begin(Desk, "Other name");
        Assert.Equal(new TerminalLoad(1, 1, 1), next.LoadOf(Desk, "Third name"));
    }

    [Fact]
    public void A_new_name_does_not_begin_a_new_count()
    {
        _record.Begin(Desk, "DESK");
        _record.Refused(Desk, "DESK");
        _record.Refused(Desk, "OTHER");

        Assert.Equal(1, _record.LoadOf(Desk, "OTHER").InAnHour);
        Assert.Equal(2, _record.Entries.Count);
    }

    [Fact]
    public void The_oldest_of_more_than_1000_entries_go_first_but_never_open_terminals()
    {
        File.WriteAllText(_path, "[" + string.Join(",", Enumerable.Range(0, 999).Select(second => Stopped($"PC {second}"))) + "]");
        var record = Open();
        record.Begin(Desk, "DESK");
        record.Add(TerminalRecordKind.Stopped, Lap, "LAST");
        Assert.Equal((1000, "PC 1", "LAST"), (record.Entries.Count, record.Entries[0].Name, record.Entries[^1].Name));

        for (var count = 0; count < 1001; count++) record.Refused($"pc:{count}", $"R {count}");
        Assert.Equal((1000, "DESK", "R 2"), (record.Entries.Count, record.Entries[0].Name, record.Entries[1].Name));
    }

    [Fact]
    public void The_file_stays_below_512_KiB()
    {
        var name = new string('ệ', 64);
        File.WriteAllText(_path, "[" + string.Join(",", Enumerable.Range(0, 900).Select(_ => Refusal(name))) + "]", Encoding.UTF8);
        var record = Open();
        Assert.False(record.WasDamaged);
        for (var count = 0; count < 200; count++) record.Refused($"pc:{count}", new string('ộ', 64));

        Assert.InRange(new FileInfo(_path).Length, 523_000, 524_288);
        Assert.InRange(record.Entries.Count, 900, 999);
        Assert.Equal(record.Entries.Count, Open().Entries.Count);
    }

    [Fact]
    public void Entries_go_after_90_days_but_not_those_of_open_terminals()
    {
        _record.Begin(Desk, "DESK");
        _record.Add(TerminalRecordKind.Stopped, Lap, "LAP");
        _clock.Advance(90 * 86_400);
        Assert.Equal(2, _record.Entries.Count);
        _clock.Advance(1);

        Assert.Equal("DESK", Assert.Single(_record.Entries).Name);
        Assert.Empty(Open().Entries);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("")]
    public void A_damaged_file_is_kept_and_a_new_one_begins(string damaged)
    {
        File.WriteAllText(_path, damaged);
        var record = Open();

        Assert.Empty(record.Entries);
        Assert.True(record.WasDamaged);
        Assert.Equal(damaged, File.ReadAllText(_path + ".bad"));
        Assert.NotNull(record.Begin(Desk, "DESK"));
        Assert.Single(Open().Entries);
    }

    [Theory]
    [InlineData("""{"kind":"terminal","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":"terminal","name":"","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":"terminal","name":"a\u0007b","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":"terminal","name":"A"}""")]
    [InlineData("""{"kind":"command","name":"A","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":99,"name":"A","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":"refused","name":"A","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("""{"kind":"refused","name":"A","time":"1970-01-01T00:00:00+00:00","last":"1970-01-01T00:00:00+00:00","times":0}""")]
    [InlineData("""{"kind":"terminal","name":"\ud800","time":"1970-01-01T00:00:00+00:00"}""")]
    [InlineData("7")]
    [InlineData("null")]
    public void A_damaged_entry_is_left_out_and_the_file_kept(string damaged)
    {
        File.WriteAllText(_path, $"[{Stopped("GOOD")},{damaged}]");
        var record = Open();

        Assert.Equal("GOOD", Assert.Single(record.Entries).Name);
        Assert.True(record.WasDamaged);
        Assert.True(File.Exists(_path + ".bad"));
    }

    [Fact]
    public void A_file_larger_than_the_app_writes_is_damaged()
    {
        File.WriteAllText(_path, "[" + Stopped("GOOD") + new string(' ', 600_000) + "]");

        Assert.True(Open().WasDamaged);
    }

    [Fact]
    public void A_file_that_cannot_be_read_yet_is_not_overwritten()
    {
        File.WriteAllText(_path, $"[{Stopped("GOOD")}]");
        TerminalRecord record;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            record = Open();
            Assert.Null(record.Begin(Desk, "DESK"));
            record.Add(TerminalRecordKind.Stopped, Desk, "DESK");
        }

        Assert.NotNull(record.Begin(Desk, "DESK"));
        Assert.Equal(["GOOD", "DESK", "DESK"], Open().Entries.Select(entry => entry.Name));
    }

    [Fact]
    public void A_file_that_was_read_late_is_cleared_and_counted_as_a_whole()
    {
        File.WriteAllText(_path, $"[{Stopped("GOOD")},{Stopped("DESK").Replace("stopped", "terminal")}]");
        TerminalRecord record;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            record = Open();
            Assert.False(record.Clear());
        }
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.False(record.Clear());
        Assert.Equal(["GOOD", "DESK"], record.Entries.Select(entry => entry.Name));
        Assert.Equal(["GOOD", "DESK"], Open().Entries.Select(entry => entry.Name));

        Assert.True(record.Clear());
        Assert.Equal(TerminalRecordKind.Cleared, Assert.Single(Open().Entries).Kind);
    }

    [Fact]
    public void A_file_that_becomes_readable_while_it_is_cleared_is_kept()
    {
        File.WriteAllText(_path, $"[{Stopped("GOOD")}]");
        var hold = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None);
        var record = new TerminalRecord(_path, new CallingClock(hold.Dispose));

        Assert.False(record.Clear());
        Assert.Equal("GOOD", Assert.Single(Open().Entries).Name);
        Assert.True(record.Clear());
        Assert.Equal(TerminalRecordKind.Cleared, Assert.Single(Open().Entries).Kind);
    }

    [Fact]
    public void A_clock_that_goes_back_does_not_lift_the_limits()
    {
        _clock.Advance(7200);
        _record.End(_record.Begin(Desk, "DESK")!.Value);
        _clock.Jump(-3600);

        Assert.Equal(new TerminalLoad(0, 1, 1), _record.LoadOf(Desk, "DESK"));
        Assert.Equal(new TerminalLoad(0, 1, 1), Open().LoadOf(Desk, "DESK"));
    }

    [Fact]
    public void The_count_reads_a_file_that_could_not_be_read_before()
    {
        File.WriteAllText(_path, $"[{Stopped("DESK").Replace("stopped", "terminal")}]");
        TerminalRecord record;
        using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.None)) record = Open();

        Assert.Equal(1, record.LoadOf(Desk, "DESK").InAnHour);
    }

    [Fact]
    public void Clearing_leaves_its_own_entry_and_open_terminals()
    {
        var number = _record.Begin(Desk, "DESK")!.Value;
        _record.Add(TerminalRecordKind.Stopped, Lap, "LAP");
        Assert.True(_record.Clear());
        Assert.Equal([TerminalRecordKind.Terminal, TerminalRecordKind.Cleared], Open().Entries.Select(entry => entry.Kind));

        _record.End(number);
        Assert.NotNull(_record.Entries[0].End);
    }

    [Fact]
    public void Each_change_is_told()
    {
        var changes = 0;
        _record.Changed += () => changes++;
        var number = _record.Begin(Desk, "DESK")!.Value;
        _record.End(number);
        _record.End(number);
        _record.End(77);

        Assert.Equal(2, changes);
    }

    private static string Stopped(string name) => $$"""{"kind":"stopped","name":"{{name}}","time":"1970-01-01T00:00:00+00:00"}""";

    private static string Refusal(string name) =>
        $$"""{"kind":"refused","name":"{{name}}","time":"1970-01-01T00:00:00+00:00","last":"1970-01-01T00:00:00+00:00","end":"1970-01-01T00:00:00.1234567+00:00","times":1}""";

    private static int Seconds(DateTimeOffset time) => (int)(time - DateTimeOffset.UnixEpoch).TotalSeconds;

    private TerminalRecord Open() => new(_path, _clock);

    private FileStream Blocked() => new(_path, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None);

    private sealed class CallingClock(Action call) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            call();
            return DateTimeOffset.UnixEpoch;
        }
    }
}
