using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class FlickEdgeTests : IDisposable
{
    private const string Pc = "pc:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string OtherPc = "pc:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";
    private static readonly ScreenRect Screen = new("A", 0, 0, 1920, 1080);
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"lazycontrol-{Guid.NewGuid():N}.json");

    public void Dispose() => File.Delete(_path);

    private FlickEdge Flick(IReadOnlyList<ScreenRect> screens, Func<string, bool> mayGetFiles, params (string Address, ScreenEdge Edge)[] placed)
    {
        var profiles = new DeviceProfileStore(_path);
        foreach (var (address, edge) in placed)
            profiles.Save(new DeviceProfile(address, address == Pc ? "Desk" : "Other") { Approved = true, Monitor = "A", Edge = edge });
        return new(profiles, () => new(screens), mayGetFiles);
    }

    [Theory]
    [InlineData(Pc, true, 1919, true)]
    [InlineData(Pc, true, 1800, false)]
    [InlineData(Pc, false, 1919, false)]
    [InlineData("AA:BB:CC:DD:EE:FF", true, 1919, false)]
    public void Only_the_edge_of_a_pc_that_gets_files_takes_a_drop(string address, bool mayGetFiles, int x, bool expected)
    {
        var target = Flick([Screen], _ => mayGetFiles, (address, ScreenEdge.Right)).At(x, 500, null);

        Assert.Equal(expected ? new FlickTarget(address, "Desk", new("A", 1916, 0, 1920, 1080)) : null, target);
    }

    [Fact]
    public void An_edge_between_monitors_takes_no_drop() =>
        Assert.Null(Flick([Screen, new("B", 1920, 0, 3840, 1080)], _ => true, (Pc, ScreenEdge.Right)).At(1919, 500, null));

    [Fact]
    public void In_a_corner_the_shown_edge_stays_while_the_pointer_is_on_it()
    {
        var flick = Flick([Screen], _ => true, (Pc, ScreenEdge.Right), (OtherPc, ScreenEdge.Top));
        var right = flick.At(1919, 20, null);
        Assert.Equal("Desk", right?.Name);
        Assert.Equal(right, flick.At(1922, -1, right));
        Assert.Equal("Other", flick.At(1900, 0, right)?.Name);
    }

    [Fact]
    public void The_other_edge_of_a_corner_is_used_when_the_nearest_pc_gets_no_files() =>
        Assert.Equal("Desk", Flick([Screen], address => address == Pc, (Pc, ScreenEdge.Right), (OtherPc, ScreenEdge.Top)).At(1910, 0, null)?.Name);
}
