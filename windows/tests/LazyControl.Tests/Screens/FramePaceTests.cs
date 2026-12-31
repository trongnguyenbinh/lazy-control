using LazyControl.Core;

namespace LazyControl.Tests.Screens;

public sealed class FramePaceTests
{
    private readonly FramePace _pace = new(maxRate: 50, maxBits: 20_000);

    [Fact]
    public void The_first_picture_stands_alone_and_later_ones_need_a_change()
    {
        Assert.Equal(new NextPicture(1, true, 10_000), _pace.Next(0, hasChanged: false));
        Assert.True(_pace.Sent(1, 100, 5));
        Assert.Null(_pace.Next(20, hasChanged: false));
        Assert.Equal(new NextPicture(2, false, 10_000), _pace.Next(20, hasChanged: true));
    }

    [Fact]
    public void Three_pictures_may_be_on_the_way()
    {
        Assert.Equal([1, 2, 3], SendMany(3, 0));
        Assert.Null(_pace.Next(60, true));

        _pace.Shown(2, 61);
        Assert.Equal(4u, _pace.Next(62, true)!.Value.Number);
        Assert.Equal(5u, _pace.Next(82, true)!.Value.Number);
        Assert.Null(_pace.Next(200, true));
    }

    [Fact]
    public void The_rate_is_kept_when_the_source_changes_more_often()
    {
        var sent = 0;
        for (var now = 0.0; now < 10_000; now += 16.7)
        {
            if (_pace.Next(now, true) is not { } picture) continue;
            _pace.Sent(picture.Number, 100, now);
            _pace.Shown(picture.Number, now + 1);
            sent++;
        }
        Assert.InRange(sent, 490, 502);
    }

    [Fact]
    public void A_report_about_a_picture_that_was_never_sent_is_refused()
    {
        _pace.Next(0, true);
        Assert.Throws<InvalidDataException>(() => _pace.Shown(1, 1));
        _pace.Sent(1, 100, 1);
        _pace.Shown(1, 2);
        _pace.Shown(1, 3);
        Assert.Throws<InvalidDataException>(() => _pace.Shown(2, 4));
    }

    [Fact]
    public void A_request_starts_again_with_a_picture_that_stands_alone_at_most_once_a_second()
    {
        SendMany(3, 0);
        _pace.Ask(100);
        Assert.Null(_pace.Next(100, true));
        _pace.Shown(3, 100);
        Assert.Equal(new NextPicture(4, true, 10_000), _pace.Next(100, false));
        _pace.Sent(4, 100, 100);

        _pace.Ask(500);
        _pace.Ask(700);
        Assert.Null(_pace.Next(1099, true));
        Assert.Equal(new NextPicture(5, true, 10_000), _pace.Next(1100, false));
    }

    [Fact]
    public void A_picture_from_before_a_new_start_is_not_sent()
    {
        _pace.Next(0, true);
        _pace.StartAlone();

        Assert.False(_pace.Sent(1, 100, 10));
        Assert.Equal(new NextPicture(2, true, 10_000), _pace.Next(20, false));
    }

    [Fact]
    public void Only_a_new_connection_forgets_pictures_that_were_not_reported()
    {
        SendMany(3, 0);
        _pace.StartAlone();
        Assert.Null(_pace.Next(1000, true));
        _pace.StartConnection();
        Assert.Equal(new NextPicture(4, true, 10_000), _pace.Next(1000, false));
    }

    [Fact]
    public void Slow_reports_lower_the_bit_rate_once_a_second_down_to_the_lowest_one()
    {
        Report(0, 151);
        Assert.Equal(7500, _pace.Bits);
        Report(400, 151);
        Assert.Equal(7500, _pace.Bits);
        Report(1100, 151);
        Assert.Equal(5625, _pace.Bits);
        for (var now = 3000; now < 30_000; now += 1200) Report(now, 200);
        Assert.Equal(1000, _pace.Bits);
    }

    [Fact]
    public void The_oldest_picture_of_a_report_counts_for_the_delay()
    {
        SendMany(3, 0);
        _pace.Shown(3, 160);

        Assert.Equal(7500, _pace.Bits);
    }

    [Fact]
    public void Five_calm_seconds_raise_the_bit_rate_up_to_the_highest_one()
    {
        for (var now = 0; now < 4900; now += 100) Report(now, 50);
        Assert.Equal(10_000, _pace.Bits);
        Report(5000, 50);
        Assert.Equal(11_000, _pace.Bits);
        for (var now = 5100; now < 60_000; now += 100) Report(now, 50);
        Assert.Equal(20_000, _pace.Bits);
    }

    [Fact]
    public void Pictures_wait_while_the_last_second_has_too_many_bytes()
    {
        Report(0, 10, size: 2_600_000);
        Assert.Null(_pace.Next(999, true));
        Assert.NotNull(_pace.Next(1000, true));
    }

    [Fact]
    public void A_picture_that_is_too_large_is_dropped_and_lowers_the_bit_rate()
    {
        _pace.Next(0, true);
        Assert.False(_pace.Sent(1, 4_194_296, 1));
        Assert.Equal(new NextPicture(2, true, 7500), _pace.Next(20, false));
        Assert.True(_pace.Sent(2, 4_194_295, 21));
    }

    [Fact]
    public void The_bit_rate_starts_at_the_lowest_one_when_half_is_less() => Assert.Equal(1000, new FramePace(30, 1500).Bits);

    private List<int> SendMany(int count, double from) => Enumerable.Range(0, count).Select(index =>
    {
        var picture = _pace.Next(from + index * 20, true)!.Value;
        _pace.Sent(picture.Number, 100, from + index * 20);
        return (int)picture.Number;
    }).ToList();

    private void Report(double now, double delay, int size = 100)
    {
        var picture = _pace.Next(now, true)!.Value;
        _pace.Sent(picture.Number, size, now);
        _pace.Shown(picture.Number, now + delay);
    }
}
