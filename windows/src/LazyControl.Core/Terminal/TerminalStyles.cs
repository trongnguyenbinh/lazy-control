namespace LazyControl.Core;

internal static class TerminalStyles
{
    private const int ByNumber = 5;
    private const int ByParts = 2;
    private const int BrightStep = 8;

    public static TerminalStyle Apply(TerminalStyle style, ReadOnlySpan<int> numbers)
    {
        if (numbers.Length == 0) return default;
        for (var index = 0; index < numbers.Length; index++)
        {
            var number = numbers[index];
            if (number is 38 or 48 or 58)
            {
                var (colour, used) = ExtendedColour(numbers[(index + 1)..]);
                if (colour is null) return style;
                if (number == 38) style = style.WithText(colour);
                else if (number == 48) style = style.WithBackground(colour);
                index += used;
            }
            else style = Apply(style, number);
        }
        return style;
    }

    private static TerminalStyle Apply(TerminalStyle style, int number) => number switch
    {
        0 => default,
        1 => style.WithBold(true),
        4 => style.WithUnderlined(true),
        7 => style.WithReversed(true),
        22 => style.WithBold(false),
        24 => style.WithUnderlined(false),
        27 => style.WithReversed(false),
        >= 30 and <= 37 => style.WithText(number - 30),
        39 => style.WithText(null),
        >= 40 and <= 47 => style.WithBackground(number - 40),
        49 => style.WithBackground(null),
        >= 90 and <= 97 => style.WithText(number - 90 + BrightStep),
        >= 100 and <= 107 => style.WithBackground(number - 100 + BrightStep),
        _ => style
    };

    private static (int? Colour, int Used) ExtendedColour(ReadOnlySpan<int> numbers) => numbers switch
    {
        [ByNumber, var colour, ..] => (TerminalColours.Nearest(colour), 2),
        [ByParts, var red, var green, var blue, ..] => (TerminalColours.Nearest(red, green, blue), 4),
        _ => (null, 0)
    };
}
