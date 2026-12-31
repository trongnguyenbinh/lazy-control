using LazyControl.Core;
using Xunit;

namespace LazyControl.Tests;

public sealed class RemoteDeviceTests
{
    private const string Address = "0123456789AB";

    [Theory]
    [InlineData("Pixel 9", "Pixel 9")]
    [InlineData("  My\r\n\u001b[31m iPad\u0000 ", "My[31m iPad")]
    [InlineData("Điện thoại", "Điện thoại")]
    [InlineData("", Address)]
    [InlineData(" \t\r\n\u0007 ", Address)]
    public void Name_has_no_control_characters_and_falls_back_to_the_address(string reported, string expected) =>
        Assert.Equal(new RemoteDevice(Address, expected), RemoteDevice.FromReportedName(Address, reported));

    [Fact]
    public void Name_is_cut_at_64_characters() =>
        Assert.Equal(new string('a', 64), RemoteDevice.FromReportedName(Address, new string('a', 65)).Name);

    [Fact]
    public void Cutting_the_name_does_not_split_an_emoji() =>
        Assert.Equal(new string('a', 63), RemoteDevice.FromReportedName(Address, new string('a', 63) + "😀").Name);
}
