namespace LazyControl.Core;

internal static class TerminalColours
{
    private const int FirstOfCube = 16;
    private const int FirstGrey = 232;
    private const int CubeSide = 6;
    private const int DarkestGrey = 8;
    private const int GreyStep = 10;
    private const int Highest = 255;
    private static readonly int[] CubeLevels = [0, 95, 135, 175, 215, 255];

    private static readonly (int Red, int Green, int Blue)[] Usual =
    [
        (12, 12, 12), (197, 15, 31), (19, 161, 14), (193, 156, 0), (0, 55, 218), (136, 23, 152), (58, 150, 221), (204, 204, 204),
        (118, 118, 118), (231, 72, 86), (22, 198, 12), (249, 241, 165), (59, 120, 255), (180, 0, 158), (97, 214, 214), (242, 242, 242)
    ];

    public static int? Nearest(int number)
    {
        if (number is < 0 or > Highest) return null;
        if (number < FirstOfCube) return number;
        if (number >= FirstGrey)
        {
            var grey = DarkestGrey + (number - FirstGrey) * GreyStep;
            return Nearest(grey, grey, grey);
        }
        var place = number - FirstOfCube;
        return Nearest(CubeLevels[place / (CubeSide * CubeSide)], CubeLevels[place / CubeSide % CubeSide], CubeLevels[place % CubeSide]);
    }

    public static int? Nearest(int red, int green, int blue)
    {
        if (red > Highest || green > Highest || blue > Highest) return null;
        var (nearest, shortest) = (0, int.MaxValue);
        for (var colour = 0; colour < Usual.Length; colour++)
        {
            var (redGap, greenGap, blueGap) = (Usual[colour].Red - red, Usual[colour].Green - green, Usual[colour].Blue - blue);
            var distance = redGap * redGap + greenGap * greenGap + blueGap * blueGap;
            if (distance < shortest) (nearest, shortest) = (colour, distance);
        }
        return nearest;
    }
}
