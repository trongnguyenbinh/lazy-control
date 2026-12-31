using System.Text;
using LazyControl.Core;

namespace LazyControl.Tests.Terminal;

internal static class ScreenReading
{
    public static string Feed(this TerminalScreen screen, string output) => Encoding.UTF8.GetString(screen.Read(Encoding.UTF8.GetBytes(output)));

    public static string Line(this TerminalScreen screen, int row) =>
        screen.CopyText(new(screen.FirstScreenLine + row, 0), new(screen.FirstScreenLine + row, 500));

    public static string[] Lines(this TerminalScreen screen, int count) => Enumerable.Range(0, count).Select(screen.Line).ToArray();

    public static (int Column, int Row) Cursor(this TerminalScreen screen) => (screen.CursorColumn, screen.CursorRow);

    public static TerminalSpan[] Spans(this TerminalScreen screen, int row) => [.. screen.LineAt(screen.FirstScreenLine + row).Spans];

    public static string State(this TerminalScreen screen)
    {
        var state = new StringBuilder($"{screen.Cursor()} {screen.IsCursorVisible} {screen.UsesApplicationKeys} {screen.IsFullScreen} {screen.FirstLine}\n");
        for (var line = screen.FirstLine; line < screen.FirstScreenLine + screen.Rows; line++)
        {
            foreach (var (text, style, cells) in screen.LineAt(line).Spans)
                state.Append($"[{text}|{style.Text},{style.Background},{style.IsBold},{style.IsUnderlined},{style.IsReversed}|{cells}]");
            state.Append('\n');
        }
        return state.ToString();
    }
}
