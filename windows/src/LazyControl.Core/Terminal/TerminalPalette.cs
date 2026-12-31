namespace LazyControl.Core;

public readonly record struct TerminalDrawing(int Text, int Background, bool IsBold = false, bool IsUnderlined = false);

public sealed class TerminalPalette
{
    public const int NormalText = 16;
    public const int NormalBackground = 17;
    private const int BrightStep = 8;
    private const double LowestContrast = 1.5;
    private readonly int[] _colours;

    public TerminalPalette(IReadOnlyList<int> colours, int text, int background)
    {
        if (colours.Count != TerminalStyle.Colours) throw new ArgumentException("A palette has 16 colours.", nameof(colours));
        _colours = [.. colours, text, background];
    }

    public TerminalDrawing Drawn(TerminalStyle style)
    {
        var text = style.Text is { } colour ? style.IsBold && colour < BrightStep ? colour + BrightStep : colour : NormalText;
        var background = style.Background ?? NormalBackground;
        if (style.IsReversed) (text, background) = (background, text);
        if (ContrastOf(_colours[text], _colours[background]) < LowestContrast) (text, background) = (NormalText, NormalBackground);
        return new(text, background, style.IsBold, style.IsUnderlined);
    }

    public static double ContrastOf(int one, int other)
    {
        var (first, second) = (LuminanceOf(one), LuminanceOf(other));
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double LuminanceOf(int colour) =>
        0.2126 * LightOf(colour >> 16) + 0.7152 * LightOf(colour >> 8) + 0.0722 * LightOf(colour);

    private static double LightOf(int part)
    {
        var share = (part & 0xFF) / 255.0;
        return share <= 0.04045 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
    }
}
