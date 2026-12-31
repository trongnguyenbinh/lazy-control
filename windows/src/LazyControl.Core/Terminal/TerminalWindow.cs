namespace LazyControl.Core;

public sealed class TerminalWindow
{
    public const int Largest = 262_144;
    private const int InControl = 65_536;

    public int Waiting { get; private set; }

    public int Room(bool inControl) => Math.Max(0, (inControl ? InControl : Largest) - Waiting);

    public void Add(int bytes)
    {
        if (bytes > Largest - Waiting) throw new InvalidDataException("More output came than the window allows.");
        Waiting += bytes;
    }

    public void Take(int bytes)
    {
        if (bytes > Waiting) throw new InvalidDataException("More output was reported than was sent.");
        Waiting -= bytes;
    }
}
