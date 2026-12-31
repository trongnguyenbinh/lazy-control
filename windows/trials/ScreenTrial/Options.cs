namespace ScreenTrial;

internal sealed record Options(string Command)
{
    public const string Usage = """
        Usage: ScreenTrial run|border [name=value ...]
          size=1920x1080            test window, in pixels
          fps=60                    pictures per second to compress
          mbit=20                   bit rate asked from the encoder
          coding=hardware|software
          encoder=hidden|visible
          copy=direct|bitmap
          content=easy|hard
          behind=yes|no             test window behind all others
          screen=0,2560             left edge and width of the screen to use
          seconds=8                 length of the measurement
        """;

    private const int LargestSide = 8192;
    private const int LargestNumber = 1000;

    public int Width { get; private set; } = 1920;
    public int Height { get; private set; } = 1080;
    public int PicturesPerSecond { get; private set; } = 60;
    public int Megabits { get; private set; } = 20;
    public bool IsHardware { get; private set; } = true;
    public bool IsHidden { get; private set; } = true;
    public bool IsDirectCopy { get; private set; } = true;
    public bool IsHardContent { get; private set; }
    public bool IsBehind { get; private set; } = true;
    public int ScreenLeft { get; private set; }
    public int ScreenWidth { get; private set; } = 2560;
    public int Seconds { get; private set; } = 8;

    public int PatternLeft => Width > ScreenWidth ? ScreenLeft + ScreenWidth - Width : ScreenLeft;

    public static Options? Parse(string[] arguments)
    {
        if (arguments.Length == 0 || arguments[0] is not ("run" or "border" or "pattern")) return null;
        var options = new Options(arguments[0]);
        return arguments.Skip(1).All(options.Read) ? options : null;
    }

    private bool Read(string argument)
    {
        if (argument.Split('=') is not [var name, var value]) return false;
        switch (name, value)
        {
            case ("size", _) when value.Split('x') is [var width, var height] && Number(width, LargestSide, out var across) && Number(height, LargestSide, out var down):
                (Width, Height) = (across, down);
                return true;
            case ("screen", _) when value.Split(',') is [var left, var width] && int.TryParse(left, out var edge) && Number(width, LargestSide, out var across):
                (ScreenLeft, ScreenWidth) = (edge, across);
                return true;
            case ("fps", _) when Number(value, LargestNumber, out var number): PicturesPerSecond = number; return true;
            case ("mbit", _) when Number(value, LargestNumber, out var number): Megabits = number; return true;
            case ("seconds", _) when Number(value, LargestNumber, out var number): Seconds = number; return true;
            case ("coding", "hardware" or "software"): IsHardware = value == "hardware"; return true;
            case ("encoder", "hidden" or "visible"): IsHidden = value == "hidden"; return true;
            case ("copy", "direct" or "bitmap"): IsDirectCopy = value == "direct"; return true;
            case ("content", "easy" or "hard"): IsHardContent = value == "hard"; return true;
            case ("behind", "yes" or "no"): IsBehind = value == "yes"; return true;
            default: return false;
        }
    }

    private static bool Number(string text, int largest, out int number) => int.TryParse(text, out number) && number >= 1 && number <= largest;
}
