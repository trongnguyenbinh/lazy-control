using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

public sealed class TerminalPaletteTests
{
    private static readonly int[] Colours =
    [
        0x000000, 0xA00000, 0x007000, 0x806000, 0x0000A0, 0x800080, 0x007080, 0x606060,
        0x505050, 0xD00000, 0x008000, 0x907000, 0x0000F0, 0xB000B0, 0x008090, 0xF0F0F0
    ];

    private readonly TerminalPalette _light = new(Colours, text: 0x101010, background: 0xFFFFFF);

    [Fact]
    public void Colours_are_drawn_after_bold_and_reversed()
    {
        Assert.Equal(new TerminalDrawing(16, 17), _light.Drawn(default));
        Assert.Equal(new TerminalDrawing(1, 17), _light.Drawn(new(1)));
        Assert.Equal(new TerminalDrawing(9, 17, IsBold: true), _light.Drawn(new(1, isBold: true)));
        Assert.Equal(new TerminalDrawing(9, 17, IsBold: true), _light.Drawn(new(9, isBold: true)));
        Assert.Equal(new TerminalDrawing(17, 1, IsUnderlined: true), _light.Drawn(new(1, isUnderlined: true, isReversed: true)));
        Assert.Equal(new TerminalDrawing(17, 16), _light.Drawn(new(isReversed: true)));
    }

    [Fact]
    public void Text_that_cannot_be_seen_gets_the_normal_colours()
    {
        Assert.Equal(new TerminalDrawing(16, 17), _light.Drawn(new(15)));
        Assert.Equal(new TerminalDrawing(16, 17), _light.Drawn(new(4, 4)));
        Assert.Equal(new TerminalDrawing(16, 17), _light.Drawn(new(0, 0, isReversed: true)));
        Assert.Equal(new TerminalDrawing(16, 17, IsBold: true), _light.Drawn(new(1, 9, isBold: true)));
        Assert.Equal(new TerminalDrawing(16, 17), _light.Drawn(new(null, 0)));
        Assert.Equal(new TerminalDrawing(4, 15), _light.Drawn(new(4, 15)));
    }

    [Theory]
    [InlineData(0x000000, 0xFFFFFF, 21.0)]
    [InlineData(0xFFFFFF, 0x000000, 21.0)]
    [InlineData(0x777777, 0xFFFFFF, 4.478)]
    [InlineData(0x123456, 0x123456, 1.0)]
    public void Contrast_is_measured_as_in_the_guidelines(int one, int other, double expected) =>
        Assert.Equal(expected, TerminalPalette.ContrastOf(one, other), 3);

    [Fact]
    public void A_palette_has_16_colours() => Assert.Throws<ArgumentException>(() => new TerminalPalette([1, 2], 0, 1));
}
