namespace LazyControl.Core;

public readonly record struct TerminalStyle
{
    public const int Colours = 16;
    private const int ColourMask = 0x1F;
    private const int BackgroundShift = 5;
    private const int BoldBit = 1 << 10, UnderlinedBit = 1 << 11, ReversedBit = 1 << 12;
    private readonly ushort _bits;

    public TerminalStyle(int? text = null, int? background = null, bool isBold = false, bool isUnderlined = false, bool isReversed = false) =>
        _bits = (ushort)(Code(text) | Code(background) << BackgroundShift
            | (isBold ? BoldBit : 0) | (isUnderlined ? UnderlinedBit : 0) | (isReversed ? ReversedBit : 0));

    public int? Text => ColourOf(_bits);
    public int? Background => ColourOf(_bits >> BackgroundShift);
    public bool IsBold => (_bits & BoldBit) != 0;
    public bool IsUnderlined => (_bits & UnderlinedBit) != 0;
    public bool IsReversed => (_bits & ReversedBit) != 0;

    public TerminalStyle Blank => new(background: Background);

    public TerminalStyle WithText(int? colour) => new(colour, Background, IsBold, IsUnderlined, IsReversed);

    public TerminalStyle WithBackground(int? colour) => new(Text, colour, IsBold, IsUnderlined, IsReversed);

    public TerminalStyle WithBold(bool isOn) => new(Text, Background, isOn, IsUnderlined, IsReversed);

    public TerminalStyle WithUnderlined(bool isOn) => new(Text, Background, IsBold, isOn, IsReversed);

    public TerminalStyle WithReversed(bool isOn) => new(Text, Background, IsBold, IsUnderlined, isOn);

    private static int Code(int? colour) => colour is null ? 0
        : colour is >= 0 and < Colours ? colour.Value + 1 : throw new ArgumentOutOfRangeException(nameof(colour));

    private static int? ColourOf(int bits) => (bits & ColourMask) is > 0 and var code ? code - 1 : null;
}
