using System.Text;

namespace LazyControl.Core;

internal sealed class TerminalInterpreter
{
    private const char Backspace = '\b', Tab = '\t', NewLine = '\n', VerticalTab = '\v', FormFeed = '\f', Return = '\r';
    private const char NoMark = '\0';
    private const char Private = '?';
    private const char LinesFrom = '`';
    private const string Lines = "◆▒␉␌␍␊°±␤␋┘┐┌└┼⎺⎻─⎼⎽├┤┴┬│≤≥π≠£·";
    private const string DeviceAnswer = "\u001b[?1;0c";
    private const int ApplicationKeysMode = 1, CursorMode = 25, FullScreenMode = 1049;
    private const int CursorQuestion = 6;
    private readonly TerminalAnswers _answers;
    private readonly TerminalTabs _tabs = new();
    private readonly TerminalPage _main;
    private TerminalPage? _full;
    private int _columns;
    private int _rows;

    public TerminalInterpreter(int columns, int rows, TerminalAnswers answers)
    {
        (_columns, _rows, _answers) = (columns, rows, answers);
        _main = new(columns, rows, Scrollback);
    }

    public TerminalScrollback Scrollback { get; } = new();
    public TerminalPage Page => _full ?? _main;
    public bool IsFullScreen => _full is not null;
    public bool IsCursorVisible { get; private set; } = true;
    public bool UsesApplicationKeys { get; private set; }

    public void Resize(int columns, int rows)
    {
        (_columns, _rows) = (columns, rows);
        _main.Resize(columns, rows);
        _full?.Resize(columns, rows);
    }

    public void Print(ReadOnlySpan<byte> letters)
    {
        if (!Page.DrawsLines) Page.Write(letters);
        else
            foreach (var letter in letters) Page.Write(new(letter >= LinesFrom ? Lines[letter - LinesFrom] : (char)letter), 1);
    }

    public void Print(Rune letter)
    {
        if (TerminalLetters.IsPlain(letter))
        {
            Page.Write(letter, 1);
            return;
        }
        if (TerminalLetters.IsWithoutShape(letter)) return;
        if (TerminalLetters.IsMark(letter)) Page.AddMark(letter);
        else if (TerminalLetters.IsInvisible(letter)) Page.Write(Rune.ReplacementChar, 1);
        else Page.Write(letter, TerminalLetters.CellsOf(letter));
    }

    public void Control(char control)
    {
        switch (control)
        {
            case Backspace:
                Page.MoveTo(Page.Column - 1, Page.Row);
                break;
            case Tab:
                Page.MoveTo(_tabs.After(Page.Column, 1, _columns - 1), Page.Row);
                break;
            case NewLine or VerticalTab or FormFeed:
                Page.NextRow();
                break;
            case Return:
                Page.MoveTo(0, Page.Row);
                break;
        }
    }

    public void Escape(char mark, char final)
    {
        switch (mark, final)
        {
            case ('(', _):
                Page.DrawsLines = final == '0';
                break;
            case (NoMark, '7'):
                Page.Save();
                break;
            case (NoMark, '8'):
                Page.Restore();
                break;
            case (NoMark, 'H'):
                _tabs.Set(Page.Column);
                break;
            case (NoMark, 'M'):
                Page.PreviousRow();
                break;
            case (NoMark, 'c'):
                ResetAll();
                break;
        }
    }

    public void Sequence(char prefix, char mark, ReadOnlySpan<int> numbers, char final)
    {
        if ((prefix, mark, final) is (NoMark, '!', 'p')) ResetModes();
        if (mark != NoMark) return;
        if (prefix == Private && final is 'h' or 'l')
            foreach (var mode in numbers) SetMode(mode, final == 'h');
        if (prefix != NoMark) return;
        if (final == 'm') Page.Style = TerminalStyles.Apply(Page.Style, numbers);
        else Command(final, numbers.Length > 0 ? numbers[0] : 0, numbers.Length > 1 ? numbers[1] : 0, numbers.Length);
    }

    private void Command(char final, int first, int second, int count)
    {
        var page = Page;
        var steps = Math.Max(1, first);
        switch (final)
        {
            case 'A':
                page.MoveUp(steps);
                break;
            case 'B':
                page.MoveDown(steps);
                break;
            case 'C':
                page.MoveTo(page.Column + steps, page.Row);
                break;
            case 'D':
                page.MoveTo(page.Column - steps, page.Row);
                break;
            case 'E':
                page.MoveDown(steps);
                page.MoveTo(0, page.Row);
                break;
            case 'F':
                page.MoveUp(steps);
                page.MoveTo(0, page.Row);
                break;
            case 'G':
                page.MoveTo(first - 1, page.Row);
                break;
            case 'd':
                page.MoveTo(page.Column, first - 1);
                break;
            case 'H' or 'f':
                page.MoveTo(second - 1, first - 1);
                break;
            case 's' when count == 0:
                page.Save();
                break;
            case 'u' when count == 0:
                page.Restore();
                break;
            case 'I':
                page.MoveTo(_tabs.After(page.Column, steps, _columns - 1), page.Row);
                break;
            case 'Z':
                page.MoveTo(_tabs.Before(page.Column, steps), page.Row);
                break;
            case 'g' when first == 0:
                _tabs.Remove(page.Column);
                break;
            case 'g' when first == 3:
                _tabs.RemoveAll();
                break;
            case 'S':
                page.ScrollUp(steps);
                break;
            case 'T':
                page.ScrollDown(steps);
                break;
            case 'L':
                page.InsertRows(steps);
                break;
            case 'M':
                page.DeleteRows(steps);
                break;
            case '@':
                page.InsertCells(steps);
                break;
            case 'P':
                page.DeleteCells(steps);
                break;
            case 'X':
                page.EraseCells(steps);
                break;
            case 'J':
                EraseRows(page, first);
                break;
            case 'K':
                EraseRow(page, first);
                break;
            case 'r':
                page.SetMargins(steps - 1, (second == 0 ? _rows : second) - 1);
                break;
            case 'n' when first == CursorQuestion:
                _answers.Add($"\u001b[{page.Row + 1};{page.Column + 1}R");
                break;
            case 'c' when first == 0:
                _answers.Add(DeviceAnswer);
                break;
        }
    }

    private static void EraseRows(TerminalPage page, int part)
    {
        if (part == 0) page.EraseBelow();
        else if (part == 1) page.EraseAbove();
        else if (part == 2) page.EraseAll();
    }

    private static void EraseRow(TerminalPage page, int part)
    {
        if (part == 0) page.EraseRowEnd();
        else if (part == 1) page.EraseRowStart();
        else if (part == 2) page.EraseRow();
    }

    private void SetMode(int mode, bool isOn)
    {
        if (mode == ApplicationKeysMode) UsesApplicationKeys = isOn;
        else if (mode == CursorMode) IsCursorVisible = isOn;
        else if (mode == FullScreenMode && isOn != IsFullScreen) SetFullScreen(isOn);
    }

    private void SetFullScreen(bool isOn)
    {
        if (!isOn)
        {
            _full = null;
            _main.Restore();
            return;
        }
        _main.Save();
        _full = new(_columns, _rows, scrollback: null) { Style = _main.Style, DrawsLines = _main.DrawsLines };
        _full.MoveTo(_main.Column, _main.Row);
    }

    private void ResetModes()
    {
        (IsCursorVisible, UsesApplicationKeys) = (true, false);
        (Page.Style, Page.DrawsLines) = (default, false);
        Page.ResetMargins();
        Page.ForgetSaved();
    }

    private void ResetAll()
    {
        _full = null;
        ResetModes();
        _tabs.Reset();
        Page.EraseAll();
        Page.MoveTo(0, 0);
    }
}
